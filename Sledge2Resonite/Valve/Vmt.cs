using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Sledge2Resonite.Valve;

/// <summary>
/// A parsed Valve material (VMT). Handles <c>patch</c> materials, conditional blocks and parameters,
/// and gives lenient typed access to values. Contains no engine types so it can be unit tested.
/// </summary>
/// <remarks>
/// Structure and edge cases follow SourceIO (MIT), which was checked against shipped game content.
/// Keys are case-insensitive, values keep their case (texture paths matter on case-sensitive systems).
/// </remarks>
internal sealed class Vmt
{
    public const string FailedToLoad = "failed_to_load";

    private const int MaxIncludeDepth = 8;

    private readonly HashSet<string> readKeys = new();
    private readonly List<string> diagnostics = new();

    private Vmt()
    {
        Shader = FailedToLoad;
        Data = new Kv1Block();
    }

    /// <summary>Lower case shader name, or <see cref="FailedToLoad"/>.</summary>
    public string Shader { get; private set; }

    public Kv1Block Data { get; private set; }

    public bool IsLoaded => Shader != FailedToLoad;

    /// <summary>Set by <see cref="ProxyFolder"/> so a material that is converted twice is folded only once.</summary>
    public bool ProxiesApplied { get; set; }

    /// <summary>Problems found while parsing, for logging.</summary>
    public IReadOnlyList<string> Diagnostics => diagnostics;

    /// <summary>All scalar parameters with lower case keys. Reading them does not mark them as used.</summary>
    public IEnumerable<KeyValuePair<string, string>> Parameters =>
        Data.Entries
            .Where(entry => !entry.IsBlock)
            .GroupBy(entry => entry.Key)
            .Select(group => new KeyValuePair<string, string>(group.Key, group.Last().Value));

    /// <summary>Scalar parameters that no typed getter has read, useful to spot unsupported features.</summary>
    public IEnumerable<string> UnreadKeys =>
        Parameters.Select(parameter => parameter.Key).Where(key => !readKeys.Contains(key));

    /// <summary>
    /// Parses a material. <paramref name="includeLoader"/> returns the text of a file referenced by a
    /// <c>patch</c> material's <c>include</c> (or null when it cannot be found).
    /// </summary>
    public static Vmt Parse(string text, string name, Func<string, string> includeLoader = null) =>
        Parse(text, name, includeLoader, 0);

    private static Vmt Parse(string text, string name, Func<string, string> includeLoader, int depth)
    {
        var vmt = new Vmt();

        Kv1Document document = Kv1Parser.Parse(text ?? string.Empty, name, ConditionContext.Default);
        vmt.diagnostics.AddRange(document.Diagnostics);

        Kv1Entry shaderEntry = document.Root.Entries.FirstOrDefault(entry => entry.IsBlock);
        if (shaderEntry == null)
        {
            vmt.diagnostics.Add($"{name}: no shader block found");
            return vmt;
        }

        vmt.Shader = shaderEntry.Key;
        vmt.Data = shaderEntry.Block;

        if (vmt.Shader == "patch")
        {
            vmt.ResolvePatch(name, includeLoader, depth);
        }

        ResolvePrefixedConditions(vmt.Data);
        ResolveConditionalBlocks(vmt.Data);
        return vmt;
    }

    #region Patch materials

    /// <summary>
    /// <c>patch</c> materials include another VMT, then apply <c>insert</c> (add or overwrite) and
    /// <c>replace</c> (overwrite only parameters the base already has).
    /// </summary>
    private void ResolvePatch(string name, Func<string, string> includeLoader, int depth)
    {
        ResolvePrefixedConditions(Data);
        ResolveConditionalBlocks(Data);

        if (!Data.TryGetValue("include", out string include) || string.IsNullOrWhiteSpace(include))
        {
            diagnostics.Add($"{name}: patch material without an include");
            return;
        }

        if (depth >= MaxIncludeDepth)
        {
            diagnostics.Add($"{name}: includes are nested deeper than {MaxIncludeDepth}, giving up");
            return;
        }

        string baseText = includeLoader?.Invoke(include.Trim());
        if (baseText == null)
        {
            diagnostics.Add($"{name}: failed to find included material '{include}'");
            return;
        }

        Vmt baseVmt = Parse(baseText, include, includeLoader, depth + 1);
        diagnostics.AddRange(baseVmt.diagnostics);

        Kv1Block insert = Data.GetBlock("insert");
        if (insert != null)
        {
            ApplyPatch(baseVmt.Data, insert, onlyExisting: false);
        }

        Kv1Block replace = Data.GetBlock("replace");
        if (replace != null)
        {
            ApplyPatch(baseVmt.Data, replace, onlyExisting: true);
        }

        Shader = baseVmt.Shader;
        Data = baseVmt.Data;
    }

    private static void ApplyPatch(Kv1Block target, Kv1Block patch, bool onlyExisting)
    {
        foreach (Kv1Entry entry in patch.Entries)
        {
            if (entry.IsBlock)
            {
                Kv1Block existing = target.GetBlock(entry.Key);
                if (existing != null)
                {
                    ApplyPatch(existing, entry.Block, onlyExisting);
                }
                else if (!onlyExisting)
                {
                    target.Add(entry.Key, entry.Block.Clone());
                }
            }
            else if (!onlyExisting || target.TryGetValue(entry.Key, out _))
            {
                target.Set(entry.Key, entry.Value);
            }
        }
    }

    #endregion

    #region Conditions

    /// <summary>
    /// Applies <c>&lt;condition&gt;?&lt;key&gt;</c> parameters such as <c>!gameconsole?$phong</c>. A resolved
    /// parameter replaces a plain key of the same name; a false one is dropped. The prefix only counts as a
    /// condition when every symbol in it is known, because an unknown one is more likely a key containing "?".
    /// </summary>
    private static void ResolvePrefixedConditions(Kv1Block block)
    {
        var kept = new List<Kv1Entry>();
        var applied = new List<Kv1Entry>();

        foreach (Kv1Entry entry in block.Entries)
        {
            int separator = entry.Key.LastIndexOf('?');
            if (separator <= 0 || separator == entry.Key.Length - 1)
            {
                kept.Add(entry);
                continue;
            }

            string condition = entry.Key.Substring(0, separator);
            string realKey = entry.Key.Substring(separator + 1);
            if (!ConditionContext.Default.IsFullyKnown(condition))
            {
                kept.Add(entry);
                continue;
            }

            bool result = ConditionContext.Default.Evaluate(condition, out string error);
            if (error != null)
            {
                kept.Add(entry);
            }
            else if (result)
            {
                applied.Add(entry.IsBlock ? new Kv1Entry(realKey, entry.Block) : new Kv1Entry(realKey, entry.Value));
            }
        }

        if (kept.Count + applied.Count != block.Entries.Count || applied.Count > 0)
        {
            foreach (Kv1Entry entry in applied)
            {
                kept.RemoveAll(existing => existing.Key == entry.Key);
                kept.Add(entry);
            }

            block.ReplaceEntries(kept);
        }

        foreach (Kv1Entry entry in block.Entries.Where(entry => entry.IsBlock))
        {
            ResolvePrefixedConditions(entry.Block);
        }
    }

    /// <summary>
    /// Flattens blocks named after a condition (<c>&gt;=dx90 { ... }</c>): their contents override the
    /// surrounding parameters when the condition holds and are discarded when it does not. Only known
    /// condition names are treated this way, so ordinary blocks such as <c>proxies</c> are untouched.
    /// </summary>
    private static void ResolveConditionalBlocks(Kv1Block block)
    {
        var kept = new List<Kv1Entry>();
        var promoted = new List<Kv1Block>();

        foreach (Kv1Entry entry in block.Entries)
        {
            if (!ConditionContext.Default.TryGetSymbol(entry.Key, out bool state))
            {
                kept.Add(entry);
            }
            else if (state && entry.IsBlock)
            {
                promoted.Add(entry.Block);
            }
        }

        if (kept.Count != block.Entries.Count)
        {
            block.ReplaceEntries(kept);

            // Applied after the surviving entries so the fallback's values win.
            foreach (Kv1Block fallback in promoted)
            {
                foreach (Kv1Entry entry in fallback.Entries)
                {
                    if (entry.IsBlock)
                    {
                        block.Add(entry);
                    }
                    else
                    {
                        block.Set(entry.Key, entry.Value);
                    }
                }
            }
        }

        foreach (Kv1Entry entry in block.Entries.Where(entry => entry.IsBlock))
        {
            ResolveConditionalBlocks(entry.Block);
        }
    }

    #endregion

    #region Typed access

    public bool Has(string key) => Data.Contains(key);

    /// <summary>
    /// Marks parameters as handled without reading a value, for ones a converter consumes in another way or
    /// has decided to ignore on purpose, so they do not show up in <see cref="UnreadKeys"/>.
    /// </summary>
    public void MarkRead(params string[] keys)
    {
        foreach (string key in keys)
        {
            readKeys.Add(Kv1Entry.NormalizeKey(key));
        }
    }

    public Kv1Block GetBlock(string key) => Data.GetBlock(key);

    /// <summary>Returns the trimmed value, or null when it is missing or empty.</summary>
    public string GetString(string key, string defaultValue = null)
    {
        string normalized = Kv1Entry.NormalizeKey(key);
        readKeys.Add(normalized);

        if (Data.TryGetValue(normalized, out string value) && !string.IsNullOrWhiteSpace(value))
        {
            return value.Trim();
        }

        return defaultValue;
    }

    public int GetInt(string key, int defaultValue = 0)
    {
        string raw = GetString(key);
        if (raw == null)
        {
            return defaultValue;
        }

        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int integer))
        {
            return integer;
        }

        return VmtVector.TryParseNumber(raw, out float number) ? (int)number : defaultValue;
    }

    public float GetFloat(string key, float defaultValue = 0f)
    {
        string raw = GetString(key);
        if (raw == null)
        {
            return defaultValue;
        }

        return VmtVector.TryParseNumber(raw.Replace("[", string.Empty).Replace("]", string.Empty), out float number)
            ? number
            : defaultValue;
    }

    public bool GetBool(string key, bool defaultValue = false) => GetInt(key, defaultValue ? 1 : 0) == 1;

    public bool TryGetVector(string key, out VmtVector vector)
    {
        string raw = GetString(key);
        if (raw != null)
        {
            return VmtVector.TryParse(raw, out vector);
        }

        vector = default;
        return false;
    }

    /// <summary>Returns a color or vector in the 0-1 range, or null when the parameter is missing.</summary>
    public float[] GetUnitVector(string key, int length, float filler = 1f) =>
        TryGetVector(key, out VmtVector vector) ? vector.ToUnitRange(length, filler) : null;

    public TextureTransform GetTransform(string key) =>
        TextureTransform.TryParse(GetString(key), out TextureTransform transform) ? transform : null;

    #endregion
}
