using Sledge2Resonite.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Sledge2Resonite.Content;

/// <summary>
/// The files of a game, as Source sees them: several folders and VPK archives searched in order, the first that has
/// a file wins. Built from the folder of an imported file, so a texture is found whether it is loose next to the VMT
/// or packed in a VPK that the game's <c>gameinfo.txt</c> lists.
/// </summary>
/// <remarks>
/// Search order: the folder that contains the imported "materials" folder first (what the person dropped), then
/// the search paths of the <c>gameinfo.txt</c> found in that folder or above it, in the order the file lists them.
/// </remarks>
internal sealed class ContentManager : IContentProvider
{
    private const int GameInfoSearchLevels = 6;
    private const string ArchiveExtension = ".vpk";
    private static readonly Regex NumberedArchive = new(@"_\d{3}\.vpk$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Dictionary<string, ContentManager> Cache = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<IContentProvider> providers;

    public ContentManager(IEnumerable<IContentProvider> providers)
    {
        this.providers = providers.ToList();
    }

    public IReadOnlyList<IContentProvider> Providers => providers;

    public string Description => "content of " + providers.Count + " location(s)";

    /// <summary>
    /// The content of the game that an imported file belongs to. The result is reused for other files of the same
    /// game until <see cref="ClearCache"/>, so a VPK directory is read once per import.
    /// </summary>
    /// <param name="importedPath">A file below a "materials" folder.</param>
    /// <param name="extraLocations">
    /// The setting "contentSearchPaths" (see <see cref="GameInfo.SplitLocations"/>): more folders and archives to search
    /// after the ones of the gameinfo.txt, for exported content that has no game folder around it.
    /// </param>
    /// <param name="searchSteam">
    /// As a last resort look in the Source games installed through Steam (see <see cref="SteamFallbackProvider"/>).
    /// </param>
    /// <param name="steamPath">An extra Steam folder or library folder to look in, besides the usual places.</param>
    public static ContentManager ForImportedFile(string importedPath, string extraLocations = null, bool searchSteam = false, string steamPath = null)
    {
        // Without a "materials" folder in the path there is no telling where the game folder is, and the
        // texture paths in the material mean nothing, so there is nothing to search.
        if (!TexturePathResolver.TryGetGameRoot(importedPath, out string gameRoot))
        {
            return new ContentManager(Array.Empty<IContentProvider>());
        }

        string cacheKey = gameRoot + "\n" + extraLocations + "\n" + searchSteam + "\n" + steamPath;
        lock (Cache)
        {
            if (!Cache.TryGetValue(cacheKey, out ContentManager manager))
            {
                manager = Build(gameRoot, extraLocations, searchSteam, steamPath);
                Cache[cacheKey] = manager;
            }

            return manager;
        }
    }

    public static void ClearCache()
    {
        lock (Cache)
        {
            Cache.Clear();
        }
    }

    public bool Exists(string path)
    {
        string normalized = ContentPath.Normalize(path);
        return providers.Any(provider => provider.Exists(normalized));
    }

    public Stream Open(string path)
    {
        string normalized = ContentPath.Normalize(path);
        foreach (IContentProvider provider in providers)
        {
            Stream stream = provider.Open(normalized);
            if (stream != null)
            {
                return stream;
            }
        }

        return null;
    }

    /// <summary>The text of a file, or null when no location has it.</summary>
    public string ReadAllText(string path)
    {
        using Stream stream = Open(path);
        if (stream == null)
        {
            return null;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>The text of the material a <c>patch</c> VMT includes, or null when it cannot be found.</summary>
    public string LoadVmtInclude(string includePath)
    {
        foreach (string candidate in ContentPath.MaterialCandidates(includePath))
        {
            string text = ReadAllText(candidate);
            if (text != null)
            {
                return text;
            }
        }

        return null;
    }

    /// <summary>The content of one installed game: the search paths of its gameinfo.txt, nothing else.</summary>
    internal static ContentManager ForGameInfo(string gameInfoPath)
    {
        var providers = new List<IContentProvider>();
        AddGameInfoPaths(providers, new HashSet<string>(StringComparer.OrdinalIgnoreCase), gameInfoPath);
        return new ContentManager(providers);
    }

    private static void AddSteamFallback(List<IContentProvider> providers, string gameRoot, string steamPath)
    {
        var roots = new List<string>();
        if (!string.IsNullOrWhiteSpace(steamPath))
        {
            roots.Add(steamPath.Trim().Trim('"').Replace('\\', '/'));
        }

        roots.AddRange(SteamLibraries.DefaultRoots());
        List<string> libraries = SteamLibraries.FindLibraries(roots);
        List<SteamGame> games = SteamLibraries.OrderByRelevance(SteamLibraries.FindGames(libraries), gameRoot);
        if (games.Count == 0)
        {
            ModLog.Info("Steam libraries: no installed Source games found" + (libraries.Count == 0 ? " (no Steam folder found, see the setting steamPath)" : string.Empty));
            return;
        }

        ModLog.Info($"Steam libraries: {games.Count} game(s) in {libraries.Count} librar{(libraries.Count == 1 ? "y" : "ies")}, searched last");
        providers.Add(new SteamFallbackProvider(games));
    }

    private static ContentManager Build(string gameRoot, string extraLocations, bool searchSteam, string steamPath)
    {
        var providers = new List<IContentProvider>();
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        AddFolder(providers, added, gameRoot);

        string gameInfoPath = FindGameInfo(gameRoot) ?? FindGameInfoBelow(gameRoot);
        if (gameInfoPath != null)
        {
            ModLog.Info($"Using {gameInfoPath} for the content search paths");
            AddGameInfoPaths(providers, added, gameInfoPath);
        }
        else
        {
            ModLog.Info($"No gameinfo.txt in {gameRoot}, in the {GameInfoSearchLevels - 1} folders above it or in the folders directly below it, " +
                        "so no .vpk archives are known. If the textures are in a game folder or archive somewhere else, " +
                        "add its path to the setting contentSearchPaths");
        }

        AddExtraLocations(providers, added, gameRoot, extraLocations);
        if (searchSteam)
        {
            AddSteamFallback(providers, gameRoot, steamPath);
        }

        ModLog.Info($"Content search order for {gameRoot}: "
            + (providers.Count == 0 ? "nothing found" : string.Join("; ", providers.Select(p => p.Description))));
        return new ContentManager(providers);
    }

    private static string FindGameInfo(string start)
    {
        string directory = start;
        for (int level = 0; level < GameInfoSearchLevels && !string.IsNullOrEmpty(directory); level++)
        {
            string found = TexturePathResolver.FindExistingPathIgnoreCase(Path.Combine(directory, "gameinfo.txt"));
            if (found != null)
            {
                return found;
            }

            directory = Path.GetDirectoryName(directory);
        }

        return null;
    }

    /// <summary>
    /// A gameinfo.txt in a folder directly below the dropped game folder (an export of a game that keeps its mod folders
    /// in "root/bms"), when there is none above. The first one in name order wins.
    /// </summary>
    private static string FindGameInfoBelow(string gameRoot)
    {
        try
        {
            foreach (string child in Directory.EnumerateDirectories(gameRoot).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                string found = TexturePathResolver.FindExistingPathIgnoreCase(Path.Combine(child, "gameinfo.txt"));
                if (found != null)
                {
                    return found;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // not listable, nothing to find there
        }

        return null;
    }

    /// <summary>
    /// The locations of the setting "contentSearchPaths". A relative one starts at the dropped game folder. A plain
    /// folder counts with the archives in it (as "folder/*" does in a gameinfo.txt), a ".vpk" is one archive.
    /// </summary>
    private static void AddExtraLocations(List<IContentProvider> providers, HashSet<string> added, string gameRoot, string extraLocations)
    {
        foreach (string location in GameInfo.SplitLocations(extraLocations))
        {
            bool rooted = location.StartsWith('/') || (location.Length > 1 && location[1] == ':');
            string full = rooted ? GameInfo.Combine(location, string.Empty) : GameInfo.Combine(gameRoot, location);

            string last = full[(full.LastIndexOf('/') + 1)..];
            bool isPattern = last.Contains('*') || last.EndsWith(ArchiveExtension, StringComparison.OrdinalIgnoreCase);
            if (!isPattern && TexturePathResolver.FindExistingDirectoryIgnoreCase(full) != null)
            {
                full += "/*";
            }

            int before = providers.Count;
            AddLocation(providers, added, full);
            ModLog.Info(providers.Count > before
                ? $"contentSearchPaths: {location} adds {providers.Count - before} location(s)"
                : $"contentSearchPaths: {location} adds nothing (not found, empty or already searched)");
        }
    }

    private static void AddGameInfoPaths(List<IContentProvider> providers, HashSet<string> added, string gameInfoPath)
    {
        string text;
        try
        {
            text = File.ReadAllText(gameInfoPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ModLog.Error($"Reading {gameInfoPath} failed: {ex.Message}");
            return;
        }

        string gameInfoDirectory = Path.GetDirectoryName(gameInfoPath).Replace('\\', '/');
        IReadOnlyList<string> engineRoots = FindEngineRoots(gameInfoDirectory);

        foreach (string value in GameInfo.ReadSearchPaths(text))
        {
            foreach (string location in GameInfo.Expand(value, gameInfoDirectory, engineRoots))
            {
                AddLocation(providers, added, location);
            }
        }
    }

    /// <summary>
    /// Where a relative search path ("hl2", "|all_source_engine_paths|hl2/...") can start: the folder above the game
    /// folder, the folders next to that (other Source games in the same library, or other mods), and the games
    /// of a Steam library when the game is a mod in "sourcemods".
    /// </summary>
    private static IReadOnlyList<string> FindEngineRoots(string gameInfoDirectory)
    {
        var roots = new List<string>();
        string parent = Path.GetDirectoryName(gameInfoDirectory)?.Replace('\\', '/');
        if (string.IsNullOrEmpty(parent))
        {
            return roots;
        }

        roots.Add(parent);
        AddChildren(roots, Path.GetDirectoryName(parent));

        string steamApps = Path.GetDirectoryName(parent);
        if (!string.IsNullOrEmpty(steamApps))
        {
            string common = TexturePathResolver.FindExistingDirectoryIgnoreCase(Path.Combine(steamApps, "common"));
            AddChildren(roots, common);
        }

        return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void AddChildren(List<string> roots, string directory)
    {
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        try
        {
            roots.AddRange(Directory.EnumerateDirectories(directory).OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .Select(d => d.Replace('\\', '/')));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // not listable, so it contributes no start folders
        }
    }

    /// <summary>
    /// A location is a folder ("hl2"), a wildcard ("hl2/*" or "hl2/*.vpk") or an archive. Source names archives
    /// without "_dir" in the gameinfo ("hl2_textures.vpk"), the file on disk has it.
    /// </summary>
    private static void AddLocation(List<IContentProvider> providers, HashSet<string> added, string location)
    {
        int slash = location.LastIndexOf('/');
        string directory = slash <= 0 ? "/" : location[..slash];
        string last = location[(slash + 1)..];

        if (last.Contains('*'))
        {
            if (last == "*")
            {
                AddFolder(providers, added, directory);
            }

            if (last == "*" || last.EndsWith(ArchiveExtension, StringComparison.OrdinalIgnoreCase))
            {
                foreach (string archive in FindArchives(directory, last))
                {
                    AddArchive(providers, added, archive);
                }
            }
        }
        else if (last.EndsWith(ArchiveExtension, StringComparison.OrdinalIgnoreCase))
        {
            string archiveName = last[..^ArchiveExtension.Length];
            string withDir = $"{directory}/{archiveName}_dir.vpk";
            string found = TexturePathResolver.FindExistingPathIgnoreCase(withDir)
                ?? TexturePathResolver.FindExistingPathIgnoreCase(location);
            if (found != null)
            {
                AddArchive(providers, added, found);
            }
        }
        else
        {
            AddFolder(providers, added, location);
        }
    }

    private static void AddFolder(List<IContentProvider> providers, HashSet<string> added, string folder)
    {
        string existing = TexturePathResolver.FindExistingDirectoryIgnoreCase(folder);
        if (existing != null && added.Add(Path.GetFullPath(existing)))
        {
            providers.Add(new LooseContentProvider(existing));
        }
    }

    private static void AddArchive(List<IContentProvider> providers, HashSet<string> added, string file)
    {
        if (!added.Add(Path.GetFullPath(file)))
        {
            return;
        }

        VpkArchive archive = VpkArchive.TryOpen(file);
        if (archive != null)
        {
            ModLog.Debug($"Opened {archive.Description}: {archive.Count} file(s)");
            providers.Add(archive);
        }
    }

    /// <summary>The directory files of the archives in a folder whose name matches a pattern like "*.vpk".</summary>
    private static IEnumerable<string> FindArchives(string directory, string pattern)
    {
        string existing = TexturePathResolver.FindExistingDirectoryIgnoreCase(directory);
        if (existing == null)
        {
            return Array.Empty<string>();
        }

        var glob = new Regex("^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase);
        try
        {
            return Directory.EnumerateFiles(existing, "*.vpk")
                .Where(file => !NumberedArchive.IsMatch(file))
                .Where(file => pattern == "*" || glob.IsMatch(Path.GetFileName(file)))
                .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }
}
