using Sledge2Resonite.Valve;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Content;

/// <summary>
/// Reads the search paths of a <c>gameinfo.txt</c>. Only string work happens here, finding the folders and
/// archives on disk is up to <see cref="ContentManager"/>.
/// </summary>
internal static class GameInfo
{
    private const string GameInfoPathToken = "|gameinfo_path|";
    private const string EnginePathsToken = "|all_source_engine_paths|";

    /// <summary>Key parts that mark a search path as holding game content (the others are for binaries, downloads, writing).</summary>
    private static readonly string[] ContentKinds = { "game", "mod", "platform" };

    /// <summary>
    /// The values of the SearchPaths that hold content, in file order (the first match wins in Source).
    /// A key may combine kinds, as in <c>game+mod+mod_write+default_write_path</c>.
    /// </summary>
    public static List<string> ReadSearchPaths(string text)
    {
        var result = new List<string>();
        Kv1Document document = Kv1Parser.Parse(text ?? string.Empty, "gameinfo.txt", ConditionContext.Default);

        Kv1Block searchPaths = document.Root.GetBlock("gameinfo")?.GetBlock("filesystem")?.GetBlock("searchpaths");
        if (searchPaths == null)
        {
            return result;
        }

        foreach (Kv1Entry entry in searchPaths.Entries)
        {
            if (entry.IsBlock || string.IsNullOrWhiteSpace(entry.Value))
            {
                continue;
            }

            if (entry.Key.Split('+').Any(part => ContentKinds.Contains(part)))
            {
                result.Add(entry.Value.Trim());
            }
        }

        return result;
    }

    /// <summary>
    /// Turns one search path value into the absolute locations it can mean, with "/" separators. The value may end in a
    /// file name, a wildcard or a ".vpk" name without "_dir", the caller decides what that means.
    /// </summary>
    /// <param name="value">A value from <see cref="ReadSearchPaths"/>.</param>
    /// <param name="gameInfoDirectory">The folder that holds the gameinfo.txt.</param>
    /// <param name="engineRoots">
    /// Folders a relative path or <c>|all_source_engine_paths|</c> can start in, most likely first: the folder
    /// above the game folder, then the folders of other installed Source games.
    /// </param>
    public static IEnumerable<string> Expand(string value, string gameInfoDirectory, IReadOnlyList<string> engineRoots)
    {
        string path = value.Replace('\\', '/');

        if (path.StartsWith(GameInfoPathToken, StringComparison.OrdinalIgnoreCase))
        {
            yield return Combine(gameInfoDirectory, path[GameInfoPathToken.Length..]);
        }
        else if (path.StartsWith(EnginePathsToken, StringComparison.OrdinalIgnoreCase))
        {
            foreach (string root in engineRoots)
            {
                yield return Combine(root, path[EnginePathsToken.Length..]);
            }
        }
        else if (path.StartsWith('|'))
        {
            // some other token this mod does not know
        }
        else if (path.StartsWith('/') || (path.Length > 1 && path[1] == ':'))
        {
            yield return Combine(path, string.Empty);
        }
        else
        {
            foreach (string root in engineRoots)
            {
                yield return Combine(root, path);
            }
        }
    }

    /// <summary>
    /// Splits the setting "contentSearchPaths" into its locations: separated by ";" or line breaks, surrounding
    /// spaces and quotes removed, backslashes turned into "/", empty entries dropped.
    /// </summary>
    public static List<string> SplitLocations(string setting)
    {
        var result = new List<string>();
        foreach (string part in (setting ?? string.Empty).Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string location = part.Trim().Trim('"', '\'').Trim().Replace('\\', '/');
            if (location.Length > 0)
            {
                result.Add(location);
            }
        }

        return result;
    }

    /// <summary>Joins two paths and resolves "." and ".." without touching the disk.</summary>
    public static string Combine(string root, string relative)
    {
        string joined = (root.TrimEnd('/', '\\') + "/" + relative.TrimStart('/', '\\')).Replace('\\', '/');

        var kept = new List<string>();
        string[] parts = joined.Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (part.Length == 0)
            {
                if (i == 0)
                {
                    kept.Add(part); // the leading slash of an absolute path
                }

                continue;
            }

            if (part == ".")
            {
                continue;
            }

            if (part == "..")
            {
                if (kept.Count > 1)
                {
                    kept.RemoveAt(kept.Count - 1);
                }

                continue; // above the root there is nothing to climb to
            }

            kept.Add(part);
        }

        string result = string.Join("/", kept);
        return result.Length == 0 ? "/" : result;
    }
}
