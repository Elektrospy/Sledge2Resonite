using System;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Valve;

/// <summary>
/// One key of a KeyValues block: either a scalar value or a nested block.
/// Keys are normalized to lower case, as Source treats them case-insensitively.
/// </summary>
internal sealed class Kv1Entry
{
    public Kv1Entry(string key, string value)
    {
        Key = NormalizeKey(key);
        Value = value;
    }

    public Kv1Entry(string key, Kv1Block block)
    {
        Key = NormalizeKey(key);
        Block = block;
    }

    public string Key { get; }

    /// <summary>The scalar value, or null when this entry is a block.</summary>
    public string Value { get; }

    /// <summary>The nested block, or null when this entry is a scalar.</summary>
    public Kv1Block Block { get; }

    public bool IsBlock => Block != null;

    public static string NormalizeKey(string key) => key.Trim().ToLowerInvariant();
}

/// <summary>
/// An ordered list of entries. Duplicate keys are kept in order, lookups return the last one.
/// </summary>
internal sealed class Kv1Block
{
    private List<Kv1Entry> entries = new();

    public IReadOnlyList<Kv1Entry> Entries => entries;

    public void Add(string key, string value) => entries.Add(new Kv1Entry(key, value));

    public void Add(string key, Kv1Block block) => entries.Add(new Kv1Entry(key, block));

    public void Add(Kv1Entry entry) => entries.Add(entry);

    public bool Contains(string key)
    {
        string normalized = Kv1Entry.NormalizeKey(key);
        return entries.Any(entry => entry.Key == normalized);
    }

    public bool TryGetValue(string key, out string value)
    {
        string normalized = Kv1Entry.NormalizeKey(key);
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            if (entries[i].Key == normalized && !entries[i].IsBlock)
            {
                value = entries[i].Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    public Kv1Block GetBlock(string key)
    {
        string normalized = Kv1Entry.NormalizeKey(key);
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            if (entries[i].Key == normalized && entries[i].IsBlock)
            {
                return entries[i].Block;
            }
        }

        return null;
    }

    /// <summary>Replaces every scalar with this key by a single new value.</summary>
    public void Set(string key, string value)
    {
        string normalized = Kv1Entry.NormalizeKey(key);
        entries.RemoveAll(entry => entry.Key == normalized && !entry.IsBlock);
        entries.Add(new Kv1Entry(normalized, value));
    }

    /// <summary>Replaces all entries, used by the passes that flatten conditions.</summary>
    public void ReplaceEntries(IEnumerable<Kv1Entry> newEntries) => entries = newEntries.ToList();

    public Kv1Block Clone()
    {
        var copy = new Kv1Block();
        foreach (Kv1Entry entry in entries)
        {
            copy.Add(entry.IsBlock ? new Kv1Entry(entry.Key, entry.Block.Clone()) : entry);
        }

        return copy;
    }
}
