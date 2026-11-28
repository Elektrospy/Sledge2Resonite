using System;
using System.IO;
using System.Linq;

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

    /// <summary>
    /// Source engine paths are case-insensitive, but Linux file systems are not ("Wood/foo" in a VMT,
    /// "wood/foo" on disk). Returns the path as it exists on disk, matching each segment ignoring case,
    /// or null when no match exists.
    /// </summary>
    public static string FindExistingPathIgnoreCase(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        if (File.Exists(path))
        {
            return path;
        }

        try
        {
            string full = Path.GetFullPath(path);
            string root = Path.GetPathRoot(full);
            string current = root;
            string[] segments = full.Substring(root.Length)
                .Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < segments.Length; i++)
            {
                string candidate = Path.Combine(current, segments[i]);
                bool isLast = i == segments.Length - 1;
                if (isLast ? File.Exists(candidate) : Directory.Exists(candidate))
                {
                    current = candidate;
                    continue;
                }

                string match = Directory.EnumerateFileSystemEntries(current)
                    .FirstOrDefault(entry => string.Equals(Path.GetFileName(entry), segments[i], StringComparison.OrdinalIgnoreCase));
                if (match == null)
                {
                    return null;
                }

                current = match;
            }

            return File.Exists(current) ? current : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string NormalizeSeparators(string path) => path.Replace('\\', '/');

    private static string RemoveTextureExtension(string path) =>
        path.EndsWith(TextureExtension, StringComparison.OrdinalIgnoreCase)
            ? path[..^TextureExtension.Length]
            : path;
}
