using Sledge2Resonite.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sledge2Resonite.Content;

/// <summary>An installed Source game: the folder of its gameinfo.txt, and the name of the Steam folder it lives in.</summary>
internal readonly record struct SteamGame(string Name, string GameInfoPath);

/// <summary>
/// Finds the Source games installed through Steam: the Steam folders of this system, the libraries listed in their
/// libraryfolders.vdf, and the games with a gameinfo.txt in "steamapps/common". Only reads folder and file names, never fails.
/// </summary>
internal static class SteamLibraries
{
    private const string SteamFolderName = "Steam";

    private static readonly Regex PathLine = new("\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The places Steam is usually installed on this system. Only the ones that exist are returned.</summary>
    public static List<string> DefaultRoots()
    {
        var candidates = new List<string>();
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrEmpty(programFilesX86))
            {
                candidates.Add(Path.Combine(programFilesX86, SteamFolderName));
            }

            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrEmpty(programFiles))
            {
                candidates.Add(Path.Combine(programFiles, SteamFolderName));
            }
        }
        else if (OperatingSystem.IsMacOS())
        {
            candidates.Add(Path.Combine(home, "Library", "Application Support", SteamFolderName));
        }
        else
        {
            candidates.Add(Path.Combine(home, ".steam", "steam"));
            candidates.Add(Path.Combine(home, ".local", "share", SteamFolderName));
            candidates.Add(Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", SteamFolderName));
        }

        return candidates.Where(Directory.Exists).ToList();
    }

    /// <summary>
    /// The library folders of the given Steam folders: the folders themselves (a Steam folder is a library too) and
    /// every "path" of their steamapps/libraryfolders.vdf. A library can be a Steam folder or a plain library folder.
    /// Without duplicates, in file order.
    /// </summary>
    public static List<string> FindLibraries(IEnumerable<string> steamRoots)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            {
                return;
            }

            string key = Canonical(folder);
            if (seen.Add(key))
            {
                result.Add(folder);
            }
        }

        foreach (string root in steamRoots)
        {
            Add(root);
            string vdf = TexturePathResolver.FindExistingPathIgnoreCase(Path.Combine(root, "steamapps", "libraryfolders.vdf"));
            if (vdf == null)
            {
                continue;
            }

            try
            {
                foreach (Match match in PathLine.Matches(File.ReadAllText(vdf)))
                {
                    Add(match.Groups[1].Value.Replace("\\\\", "\\"));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // unreadable, the other libraries still count
            }
        }

        return result;
    }

    /// <summary>
    /// The games of the libraries that have a gameinfo.txt, in their Steam folder or directly below it ("Black Mesa/bms").
    /// A folder with several mod folders gives several games with the same name.
    /// </summary>
    public static List<SteamGame> FindGames(IEnumerable<string> libraries)
    {
        var games = new List<SteamGame>();
        foreach (string library in libraries)
        {
            string common = TexturePathResolver.FindExistingDirectoryIgnoreCase(Path.Combine(library, "steamapps", "common"));
            if (common == null)
            {
                continue;
            }

            try
            {
                foreach (string gameFolder in Directory.EnumerateDirectories(common).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                {
                    string name = Path.GetFileName(gameFolder);
                    var folders = new List<string> { gameFolder };
                    folders.AddRange(Directory.EnumerateDirectories(gameFolder).OrderBy(d => d, StringComparer.OrdinalIgnoreCase));
                    foreach (string folder in folders)
                    {
                        string gameInfo = TexturePathResolver.FindExistingPathIgnoreCase(Path.Combine(folder, "gameinfo.txt"));
                        if (gameInfo != null)
                        {
                            games.Add(new SteamGame(name, gameInfo));
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // a library that cannot be listed has no games for us
            }
        }

        return games;
    }

    /// <summary>
    /// Puts the games whose name occurs in <paramref name="importedPath"/> first ("Black Mesa" for an export in
    /// ".../Black Mesa/root"), ignoring case, spaces and punctuation. The order of the others stays.
    /// </summary>
    public static List<SteamGame> OrderByRelevance(IEnumerable<SteamGame> games, string importedPath)
    {
        string haystack = Squash(importedPath);
        return games
            .Select((game, index) => (game, index, relevant: Squash(game.Name).Length >= 3 && haystack.Contains(Squash(game.Name))))
            .OrderBy(entry => entry.relevant ? 0 : 1)
            .ThenBy(entry => entry.index)
            .Select(entry => entry.game)
            .ToList();
    }

    private static string Squash(string text) =>
        new string((text ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static string Canonical(string folder)
    {
        try
        {
            string full = Path.GetFullPath(folder);
            FileSystemInfo target = new DirectoryInfo(full).ResolveLinkTarget(true);
            return (target?.FullName ?? full).TrimEnd('/', '\\');
        }
        catch (Exception)
        {
            return folder.TrimEnd('/', '\\');
        }
    }
}
