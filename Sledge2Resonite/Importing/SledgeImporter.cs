using Elements.Core;
using FrooxEngine;
using FrooxEngine.Undo;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Content;
using Sledge2Resonite.Materials;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using File = System.IO.File;
using Path = System.IO.Path;
using Stream = System.IO.Stream;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Imports dropped Source engine files (.vtf textures, .vmt materials, .raw LUTs, .pcf particle systems) into the focused world.
/// </summary>
internal sealed class SledgeImporter
{
    private const string ImportedPrefix = "Imported ";

    /// <summary>
    /// VMT properties that reference other textures. These are loaded before the material is built.
    /// </summary>
    private static readonly HashSet<string> TextureProperties =
        [
            "$basetexture", "$detail", "$normalmap", "$bumpmap", "$normalmap2",
            "$refracttinttexture", "$heightmap", "$iris", "$corneatexture",
            "$envmapmask", "$selfillumtexture", "$selfillummask",
        ];

    // One grid for the whole batch, created when the number of files is known.
    private ImportGrid grid = new();

    public static async Task ImportAsync(IEnumerable<string> files)
    {
        ModLog.Info("ImportAsync: switching to background thread");
        await default(ToBackground);
        ModLog.Info("ImportAsync: on background thread");
        try
        {
            await new SledgeImporter().ImportFilesAsync(files);
        }
        catch (Exception ex)
        {
            ModLog.Error($"Sledge import failed: {ex}");
        }
        finally
        {
            SledgeAssetCache.Clear();
            ContentManager.ClearCache();
        }

        ModLog.Info("ImportAsync: done");
        await default(ToWorld);
    }

    private async Task ImportFilesAsync(IEnumerable<string> files)
    {
        ModLog.Info("Importing files");

        var existing = new List<string>();
        foreach (string path in files.ToArray())
        {
            ModLog.Debug($"Does {path} exist?");
            if (File.Exists(path))
            {
                existing.Add(path);
            }
        }

        // The six files of a complete sky are one item, everything else is one item per file.
        IReadOnlyList<BatchItem> items = SkyFaces.Plan(existing);
        grid = new ImportGrid();

        for (int index = 0; index < items.Count; index++)
        {
            BatchItem item = items[index];

            // Every item has its own indicator, in Resonite's own import progress display, on the slot that is created for it.
            var progress = new ImportProgress(item.DisplayName, index, items.Count, grid);
            try
            {
                if (item.Sky != null)
                {
                    await SkyImporter.ImportAsync(item.Sky, progress);
                    continue;
                }

                string path = item.Path;
                switch (Path.GetExtension(path).ToLowerInvariant())
                {
                    case ".vtf":
                        await ImportVtfAsync(path, progress);
                        break;
                    case ".vmt":
                        await ImportVmtAsync(path, progress);
                        break;
                    case ".raw":
                        await ImportLutAsync(path, progress);
                        break;
                    case ".pcf":
                        await ParticleImporter.ImportAsync(path, progress, grid);
                        break;
                    default:
                        ModLog.Error($"Unknown file ending: {Path.GetExtension(path)}");
                        break;
                }
            }
            catch (Exception ex)
            {
                // An item that fails does not stop the ones after it.
                ModLog.Error($"Importing {item.DisplayName} failed: {ex}");
                progress.Fail("Import failed: " + ex.Message);
            }
        }

        // The size of every item is known now, so give each one the room it needs.
        await grid.FinishAsync();
    }

    private async Task ImportVtfAsync(string path, ImportProgress progress)
    {
        string name = Path.GetFileNameWithoutExtension(path);

        progress.Report(ImportPhases.Load.Start, "Reading the texture");
        VtfFile vtf = LoadDroppedVtf(path);
        if (vtf == null)
        {
            progress.Fail("The texture could not be read");
            return;
        }

        progress.Report(ImportPhases.Load.End, "Texture read");
        await default(ToWorld);
        Slot slot = TryCreateImportSlot("Texture: " + name);
        if (slot == null)
        {
            progress.Fail("The slot could not be created");
            return;
        }

        grid.Place(slot);
        await progress.AttachAsync(slot);

        try
        {
            await VtfTextureImporter.CreateTextureQuadAsync(name, vtf, slot, progress);
            progress.Done(ImportedPrefix + name);
        }
        catch (Exception ex)
        {
            ModLog.Error($"Creating the texture quad for {name} failed: {ex}");
            progress.Fail("Import failed: " + ex.Message);
        }
    }

    private static async Task ImportVmtAsync(string path, ImportProgress progress)
    {
        string materialName = Path.GetFileNameWithoutExtension(path);

        string vmtText;
        try
        {
            vmtText = await File.ReadAllTextAsync(path);
        }
        catch (Exception ex)
        {
            ModLog.Error($"Reading {path} failed: {ex.Message}");
            return;
        }

        progress.Report(ImportPhases.Load.Start, "Reading the material");
        ContentManager content = ContentManager.ForImportedFile(path, ModSettings.ContentSearchPaths, ModSettings.SearchSteamLibraries, ModSettings.SteamPath);
        Vmt material = Vmt.Parse(vmtText, materialName, content.LoadVmtInclude);

        foreach (string diagnostic in material.Diagnostics)
        {
            ModLog.Debug(diagnostic);
        }

        if (!material.IsLoaded)
        {
            ModLog.Error($"{path} does not contain a material definition");
            return;
        }

        LoadReferencedTextures(material, content);
        progress.Report(ImportPhases.Load.End, "Textures read");
        await CreateMaterialOrbAsync(materialName, material, progress);
        progress.Done(ImportedPrefix + materialName);
    }

    private async Task ImportLutAsync(string path, ImportProgress progress)
    {
        string name = Path.GetFileNameWithoutExtension(path);

        await default(ToWorld);
        Slot slot = TryCreateImportSlot("LUT: " + name);
        if (slot == null)
        {
            progress.Fail("The slot could not be created");
            return;
        }

        grid.Place(slot);
        await progress.AttachAsync(slot);
        progress.Report(ImportPhases.Textures.Start, "Importing the LUT");
        await LutImporter.ImportAsync(path, slot);
        progress.Done(ImportedPrefix + name);
    }

    internal static void LoadReferencedTextures(Vmt material, ContentManager content)
    {
        foreach (KeyValuePair<string, string> property in material.Parameters)
        {
            if (!TextureProperties.Contains(property.Key))
            {
                continue;
            }

            LoadContentTexture(content, property.Value);
        }
    }

    private static async Task CreateMaterialOrbAsync(string materialName, Vmt material, IImportProgress progress)
    {
        ModLog.Info($"Current material shader: {material.Shader}");

        IMaterialConverter converter = MaterialConverters.Default.Resolve(material.Shader, out bool isFallback);
        if (isFallback)
        {
            ModLog.Info($"No converter for shader '{material.Shader}', using {converter.GetType().Name} instead");
        }

        await default(ToBackground);
        await converter.ConvertAsync(material, materialName, progress);
    }

    /// <summary>
    /// Returns the VTF a VMT refers to ("models/props/lamp"), reading it from the game content the first time:
    /// loose files next to the material or the archives and folders of the game's gameinfo.txt.
    /// Returns null when it cannot be found or loaded.
    /// </summary>
    internal static VtfFile LoadContentTexture(ContentManager content, string texturePath)
    {
        if (string.IsNullOrWhiteSpace(texturePath))
        {
            ModLog.Error("Texture path is empty or null!");
            return null;
        }

        if (SledgeAssetCache.TryGetContentTexture(texturePath, out VtfFile cached))
        {
            return cached;
        }

        string contentPath = ContentPath.Texture(texturePath);
        using Stream stream = content.Open(contentPath);
        if (stream == null)
        {
            ModLog.Info($"Texture not found in the game content ({content.Description}): {contentPath}");
            return null;
        }

        try
        {
            var vtf = new VtfFile(stream);
            SledgeAssetCache.AddTextureByPath(texturePath, vtf);
            return vtf;
        }
        catch (Exception ex)
        {
            ModLog.Error($"Couldn't load vtf {contentPath}, error: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Returns the VTF that was dropped as a file, reading it from disk the first time. It is remembered by file
    /// name, so a material imported in the same run can use it. Returns null when it cannot be loaded.
    /// </summary>
    private static VtfFile LoadDroppedVtf(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        if (SledgeAssetCache.TryGetTexture(name, out VtfFile cached))
        {
            return cached;
        }

        try
        {
            using FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var vtf = new VtfFile(stream);
            SledgeAssetCache.AddTexture(name, vtf);
            return vtf;
        }
        catch (Exception ex)
        {
            ModLog.Error($"Couldn't load vtf {path}, error: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Adds an undoable slot to the focused world. Must be called on the world thread.
    /// </summary>
    internal static Slot TryCreateImportSlot(string name)
    {
        try
        {
            Slot slot = Engine.Current.WorldManager.FocusedWorld.AddSlot(name);
            slot.CreateSpawnUndoPoint();
            return slot;
        }
        catch (Exception ex)
        {
            ModLog.Error($"Couldn't add slot \"{name}\" to world, error: {ex.Message}");
            return null;
        }
    }
}
