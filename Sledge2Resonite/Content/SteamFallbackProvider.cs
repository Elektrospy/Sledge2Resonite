using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Sledge2Resonite.Content;

/// <summary>
/// The last place to look: the Source games installed through Steam. Used when a texture is in none of the folders and
/// archives the dropped material points to (an export that lies outside the game). Nothing is read until the first
/// lookup, and the games are opened one after another, the ones named like the dropped path first, so a game that
/// has the file is the only one opened when it comes first. A game that had a file is asked first the next time.
/// </summary>
internal sealed class SteamFallbackProvider : IContentProvider
{
    private readonly List<SteamGame> games;
    private readonly Dictionary<int, ContentManager> opened = new();
    private readonly HashSet<string> missing = new(StringComparer.OrdinalIgnoreCase);
    private readonly object gate = new();
    private int lastHit = -1;

    public SteamFallbackProvider(IEnumerable<SteamGame> games)
    {
        this.games = games.ToList();
    }

    public string Description => $"Steam games ({games.Count})";

    public bool Exists(string path) => Find(path) >= 0;

    public Stream Open(string path)
    {
        lock (gate)
        {
            int index = Find(path);
            return index < 0 ? null : GetGame(index)?.Open(path);
        }
    }

    private int Find(string path)
    {
        lock (gate)
        {
            if (missing.Contains(path))
            {
                return -1;
            }

            if (lastHit >= 0 && GetGame(lastHit)?.Exists(path) == true)
            {
                return lastHit;
            }

            for (int i = 0; i < games.Count; i++)
            {
                if (i != lastHit && GetGame(i)?.Exists(path) == true)
                {
                    if (lastHit != i)
                    {
                        ModLog.Info($"Found {path} in the Steam game {games[i].Name} ({games[i].GameInfoPath})");
                    }

                    lastHit = i;
                    return i;
                }
            }

            missing.Add(path);
            return -1;
        }
    }

    private ContentManager GetGame(int index)
    {
        if (!opened.TryGetValue(index, out ContentManager manager))
        {
            ModLog.Info($"Searching the Steam game {games[index].Name} ({games[index].GameInfoPath})");
            manager = ContentManager.ForGameInfo(games[index].GameInfoPath);
            opened[index] = manager;
        }

        return manager;
    }
}
