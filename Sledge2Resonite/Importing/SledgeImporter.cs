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
/// Imports dropped Source engine files (.vtf textures, .vmt materials, .raw LUTs) into the focused world.
/// </summary>
internal sealed class SledgeImporter
{
    /// <summary>
    /// VMT properties that reference other textures. These are loaded before the material is built.
    /// </summary>
    private static readonly HashSet<string> TextureProperties = new()
    {
        "$basetexture", "$detail", "$normalmap", "$bumpmap", "$normalmap2",
        "$refracttinttexture", "$heightmap",
        "$envmapmask", "$selfillumtexture", "$selfillummask",
    };

    private readonly ImportGrid grid = new();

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

        foreach (string path in files.ToArray())
        {
            ModLog.Debug($"Does {path} exist?");
            if (!File.Exists(path))
            {
                continue;
            }

            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".vtf":
                    await ImportVtfAsync(path);
                    break;
                case ".vmt":
                    await ImportVmtAsync(path);
                    break;
                case ".raw":
                    await ImportLutAsync(path);
                    break;
                default:
                    ModLog.Error($"Unknown file ending: {Path.GetExtension(path)}");
                    break;
            }
        }
    }

    private async Task ImportVtfAsync(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);

        VtfFile vtf = LoadDroppedVtf(path);
        if (vtf == null)
        {
            return;
        }

        await default(ToWorld);
        Slot slot = TryCreateImportSlot("Texture: " + name);
        if (slot == null)
        {
            return;
        }

        grid.Place(slot);

        try
        {
            await VtfTextureImporter.CreateTextureQuadAsync(name, vtf, slot);
        }
        catch (Exception ex)
        {
            ModLog.Error($"Creating the texture quad for {name} failed: {ex}");
        }
    }

    private async Task ImportVmtAsync(string path)
    {
        string materialName = Path.GetFileNameWithoutExtension(path);

        string vmtText;
        try
        {
            vmtText = File.ReadAllText(path);
        }
        catch (Exception ex)
        {
            ModLog.Error($"Reading {path} failed: {ex.Message}");
            return;
        }

        ContentManager content = ContentManager.ForImportedFile(path);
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
        await CreateMaterialOrbAsync(materialName, material);
    }

    private async Task ImportLutAsync(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);

        await default(ToWorld);
        Slot slot = TryCreateImportSlot("LUT: " + name);
        if (slot == null)
        {
            return;
        }

        grid.Place(slot);
        await LutImporter.ImportAsync(path, slot);
    }

    private static void LoadReferencedTextures(Vmt material, ContentManager content)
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

    private static async Task CreateMaterialOrbAsync(string materialName, Vmt material)
    {
        ModLog.Info($"Current material shader: {material.Shader}");

        IMaterialConverter converter = MaterialConverters.Default.Resolve(material.Shader, out bool isFallback);
        if (isFallback)
        {
            ModLog.Info($"No converter for shader '{material.Shader}', using {converter.GetType().Name} instead");
        }

        await default(ToBackground);
        await converter.ConvertAsync(material, materialName);
    }

    /// <summary>
    /// Returns the VTF a VMT refers to ("models/props/lamp"), reading it from the game content the first time:
    /// loose files next to the material or the archives and folders of the game's gameinfo.txt.
    /// Returns null when it cannot be found or loaded.
    /// </summary>
    private static VtfFile LoadContentTexture(ContentManager content, string texturePath)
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
            ModLog.Info($"Texture not found in the game content: {contentPath}");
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
    private static Slot TryCreateImportSlot(string name)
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
