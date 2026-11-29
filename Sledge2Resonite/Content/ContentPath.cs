using System;
using System.Collections.Generic;

namespace Sledge2Resonite.Content;

/// <summary>
/// Path rules shared by every content provider. Source paths are relative to the game folder, use either kind of
/// separator and ignore case, so providers are always asked for the normalised form: lower case, "/" separators,
/// no leading slash, no "." or ".." segments (".." never climbs out of the root).
/// </summary>
internal static class ContentPath
{
    private const string TextureExtension = ".vtf";
    private const string MaterialExtension = ".vmt";
    private const string MaterialsFolder = "materials/";

    public static string Normalize(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return string.Empty;
        }

        var kept = new List<string>();
        foreach (string part in path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
            {
                continue;
            }

            if (part == "..")
            {
                if (kept.Count > 0)
                {
                    kept.RemoveAt(kept.Count - 1);
                }

                continue;
            }

            kept.Add(part);
        }

        return string.Join("/", kept).ToLowerInvariant();
    }

    /// <summary>
    /// Identity of a texture referenced from a VMT: "Models\Props\Lamp.vtf" gives "models/props/lamp". Two textures
    /// with the same file name in different folders have different ids.
    /// </summary>
    public static string TextureId(string vmtValue)
    {
        string path = Normalize(vmtValue);
        return path.EndsWith(TextureExtension, StringComparison.Ordinal)
            ? path[..^TextureExtension.Length]
            : path;
    }

    /// <summary>Content path of the VTF a VMT refers to: "models/props/lamp" gives "materials/models/props/lamp.vtf".</summary>
    public static string Texture(string vmtValue) => MaterialsFolder + TextureId(vmtValue) + TextureExtension;

    /// <summary>
    /// Content paths to try for a <c>patch</c> include. Source stores them relative to the game folder
    /// ("materials/models/foo.vmt"), but some content omits the "materials/" prefix or the extension.
    /// </summary>
    public static IEnumerable<string> MaterialCandidates(string includePath)
    {
        string path = Normalize(includePath);
        if (path.Length == 0)
        {
            yield break;
        }

        if (!path.EndsWith(MaterialExtension, StringComparison.Ordinal))
        {
            path += MaterialExtension;
        }

        yield return path;
        if (!path.StartsWith(MaterialsFolder, StringComparison.Ordinal))
        {
            yield return MaterialsFolder + path;
        }
    }
}
