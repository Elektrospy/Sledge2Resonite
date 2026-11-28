using System;

namespace Sledge2Resonite.Utilities;

/// <summary>
/// Resolves texture references found in VMT files.
/// </summary>
internal static class TexturePathResolver
{
    private const string MaterialsFolder = "/materials/";
    private const string TextureExtension = ".vtf";

    /// <summary>
    /// "models/props/lamp" or "models\props\lamp.vtf" -> "lamp". VTF files are cached by file name only.
    /// </summary>
    public static string GetTextureName(string texturePath)
    {
        string path = RemoveTextureExtension(NormalizeSeparators(texturePath));
        int lastSlash = path.LastIndexOf('/');
        return lastSlash < 0 ? path : path.Substring(lastSlash + 1);
    }

    /// <summary>
    /// Finds the folder that contains "materials" in the path of a material, e.g.
    /// <c>C:/Steam/.../bms/materials/models/lamp.vmt</c> gives <c>C:/Steam/.../bms</c>.
    /// Works with both kinds of separator.
    /// </summary>
    public static bool TryGetGameRoot(string materialPath, out string gameRoot)
    {
        gameRoot = null;
        if (string.IsNullOrEmpty(materialPath))
        {
            return false;
        }

        string path = NormalizeSeparators(materialPath);
        int index = path.LastIndexOf(MaterialsFolder, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return false;
        }

        gameRoot = path.Substring(0, index);
        return true;
    }

    /// <summary>
    /// Builds the absolute .vtf path of a texture from the path of the VMT that references it.
    /// <code>
    /// texture (from vmt): models/props_blackmesa/lamppost03_grey_on
    /// material path:      C:/Steam/.../bms/materials/models/props_blackmesa/lamppost.vmt
    /// result:             C:/Steam/.../bms/materials/models/props_blackmesa/lamppost03_grey_on.vtf
    /// </code>
    /// Returns an empty string when the path cannot be resolved.
    /// </summary>
    public static string Resolve(string textureName, string materialPath)
    {
        if (string.IsNullOrEmpty(textureName))
        {
            return string.Empty;
        }

        if (!TryGetGameRoot(materialPath, out string gameRoot))
        {
            ModLog.Error($"Material path does not contain a 'materials' folder: {materialPath}");
            return string.Empty;
        }

        string relativePath = RemoveTextureExtension(NormalizeSeparators(textureName)).TrimStart('/');
        return gameRoot + MaterialsFolder + relativePath + TextureExtension;
    }

    private static string NormalizeSeparators(string path) => path.Replace('\\', '/');

    private static string RemoveTextureExtension(string path) =>
        path.EndsWith(TextureExtension, StringComparison.OrdinalIgnoreCase)
            ? path.Substring(0, path.Length - TextureExtension.Length)
            : path;
}
