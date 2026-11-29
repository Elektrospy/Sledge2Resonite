using Sledge2Resonite.Content;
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
    /// "models/props/lamp" or "models\props\lamp.vtf" -> "lamp". The file name only, for display and for textures
    /// dropped on their own. Use <see cref="GetTextureKey"/> to tell textures apart.
    /// </summary>
    public static string GetTextureName(string texturePath)
    {
        string path = RemoveTextureExtension(NormalizeSeparators(texturePath));
        int lastSlash = path.LastIndexOf('/');
        return lastSlash < 0 ? path : path.Substring(lastSlash + 1);
    }

    /// <summary>
    /// "Models\Props\Lamp.vtf" -> "models/props/lamp". Unlike <see cref="GetTextureName"/> the folder is kept, so two
    /// textures with the same file name in different folders stay apart.
    /// </summary>
    public static string GetTextureKey(string texturePath) => ContentPath.TextureId(texturePath);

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
    /// Source engine paths are case-insensitive, but Linux file systems are not ("Wood/foo" in a VMT,
    /// "wood/foo" on disk). Returns the path as it exists on disk, matching each segment ignoring case,
    /// or null when no match exists.
    /// </summary>
    public static string FindExistingPathIgnoreCase(string path) => FindIgnoreCase(path, wantDirectory: false);

    /// <summary>Like <see cref="FindExistingPathIgnoreCase"/>, for a folder.</summary>
    public static string FindExistingDirectoryIgnoreCase(string path) => FindIgnoreCase(path, wantDirectory: true);

    private static string FindIgnoreCase(string path, bool wantDirectory)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        if (wantDirectory ? Directory.Exists(path) : File.Exists(path))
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
                bool needsFile = !wantDirectory && i == segments.Length - 1;
                if (needsFile ? File.Exists(candidate) : Directory.Exists(candidate))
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

            return (wantDirectory ? Directory.Exists(current) : File.Exists(current)) ? current : null;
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
