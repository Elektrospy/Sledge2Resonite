using System;
using System.Collections.Generic;
using System.IO;

namespace Sledge2Resonite.Content;

/// <summary>
/// Reads files from a folder on disk, matching every path segment ignoring case. A VMT that says "Wood/Plank" finds
/// "wood/plank.vtf" on a case-sensitive file system, which Source content relies on.
/// </summary>
/// <remarks>
/// Each folder is listed once and remembered for the life of the provider, so many lookups in a large folder cost
/// one listing, not one per file. Create a new provider (or call <see cref="ContentManager.ClearCache"/>) to see changes on disk.
/// </remarks>
internal sealed class LooseContentProvider : IContentProvider
{
    private readonly object gate = new();

    // real folder -> (lower case entry name -> real full path); null when the folder cannot be listed
    private readonly Dictionary<string, Dictionary<string, string>> listings = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> resolved = new(StringComparer.Ordinal);

    public LooseContentProvider(string root)
    {
        Root = root;
    }

    public string Root { get; }

    public string Description => "folder " + Root;

    public bool Exists(string path) => Resolve(path) != null;

    public Stream Open(string path)
    {
        string full = Resolve(path);
        if (full == null)
        {
            return null;
        }

        try
        {
            return new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ModLog.Error($"Reading {full} failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>The path of the file as it is spelled on disk, or null when there is no such file.</summary>
    public string Resolve(string path)
    {
        string key = ContentPath.Normalize(path);
        if (key.Length == 0)
        {
            return null;
        }

        lock (gate)
        {
            if (!resolved.TryGetValue(key, out string result))
            {
                result = Walk(key);
                resolved[key] = result;
            }

            return result;
        }
    }

    private string Walk(string key)
    {
        string current = Root;
        foreach (string segment in key.Split('/'))
        {
            Dictionary<string, string> entries = List(current);
            if (entries == null || !entries.TryGetValue(segment, out current))
            {
                return null;
            }
        }

        return File.Exists(current) ? current : null;
    }

    private Dictionary<string, string> List(string directory)
    {
        if (listings.TryGetValue(directory, out Dictionary<string, string> cached))
        {
            return cached;
        }

        Dictionary<string, string> map = null;
        try
        {
            if (Directory.Exists(directory))
            {
                map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
                {
                    string lower = Path.GetFileName(entry).ToLowerInvariant();
                    map.TryAdd(lower, entry);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            map = null;
        }

        listings[directory] = map;
        return map;
    }
}
