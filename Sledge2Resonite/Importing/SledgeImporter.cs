using Elements.Core;
using FrooxEngine;
using FrooxEngine.Undo;
using Sledge.Formats.Texture.Vtf;
using Sledge.Formats.Valve;
using Sledge2Resonite.Materials;
using Sledge2Resonite.Preprocessing;
using Sledge2Resonite.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using File = System.IO.File;
using Path = System.IO.Path;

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
        "$basetexture", "$detail", "$normalmap", "$bumpmap", "$heightmap",
        "$envmapmask", "$selfillumtexture", "$selfillummask",
    };

    private readonly SerialisedObjectFormatter valveFormatter = new();
    private readonly ImportGrid grid = new();

    public static async Task ImportAsync(IEnumerable<string> files)
    {
        await default(ToBackground);
        try
        {
            await new SledgeImporter().ImportFilesAsync(files);
        }
        finally
        {
            SledgeAssetCache.Clear();
        }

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

        VtfFile vtf = LoadVtfIntoCache(path);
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

        // Clean up the vmt before handing it over to the format library for parsing
        if (!VmtPreprocessor.TryPreprocess(vmtText, out string cleanedVmt))
        {
            return;
        }

        SerialisedObject material = TryDeserializeFirstObject(cleanedVmt);
        if (material == null)
        {
            ModLog.Error($"{path} does not contain a material definition");
            return;
        }

        LoadReferencedTextures(material, path);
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

    private SerialisedObject TryDeserializeFirstObject(string valveText)
    {
        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(valveText));
            return valveFormatter.Deserialize(stream).ToList().FirstOrDefault();
        }
        catch (Exception ex)
        {
            ModLog.Error($"valve deserialize error: {ex.Message}");
            return null;
        }
    }

    private static void LoadReferencedTextures(SerialisedObject material, string vmtPath)
    {
        foreach (KeyValuePair<string, string> property in material.Properties)
        {
            if (!TextureProperties.Contains(property.Key))
            {
                continue;
            }

            string texturePath = TexturePathResolver.Resolve(property.Value, vmtPath);
            if (string.IsNullOrEmpty(texturePath))
            {
                ModLog.Error("Texture path is empty or null!");
                continue;
            }

            LoadVtfIntoCache(texturePath);
        }
    }

    private static async Task CreateMaterialOrbAsync(string materialName, SerialisedObject material)
    {
        ModLog.Info($"Current material shader: {material.Name}");

        // TODO: pick a parser based on the shader name (e.g. LightMappedGeneric)
        await default(ToBackground);
        await new VertexLitGenericParser().ParseMaterial(material.Properties, materialName);
    }

    /// <summary>
    /// Returns the VTF at <paramref name="path"/>, reading it from disk the first time.
    /// Returns null when it cannot be loaded.
    /// </summary>
    private static VtfFile LoadVtfIntoCache(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        if (SledgeAssetCache.TryGetTexture(name, out VtfFile cached))
        {
            return cached;
        }

        if (!File.Exists(path))
        {
            ModLog.Debug($"Texture {path} does not exist");
            return null;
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
