using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Sledge2Resonite.Valve;

/// <summary>What <see cref="ProxyFolder"/> did with the proxies of one material, one line each, for the log.</summary>
internal sealed class ProxyReport
{
    /// <summary>Proxies that came out as a constant and were written into the material's parameters.</summary>
    public List<string> Folded { get; } = new();

    /// <summary>Proxies that were not applied, with the reason. The value in the material is used instead.</summary>
    public List<string> Unsupported { get; } = new();

    public bool IsEmpty => Folded.Count == 0 && Unsupported.Count == 0;
}

/// <summary>
/// Evaluates the proxies of a material that give the same result every frame (<c>Equals</c>, <c>Add</c>,
/// <c>Subtract</c>, <c>Multiply</c>, <c>Divide</c>, <c>Abs</c>, <c>Clamp</c>, <c>LessOrEqual</c>,
/// <c>SelectFirstIfNonZero</c>) and writes the results back as plain parameters, so every converter sees the
/// value the game would show. Proxies that change over time or depend on the game (<c>Sine</c>,
/// <c>LinearRamp</c>, noise, player or entity driven ones) cannot become a static value; they are reported, the
/// material keeps the value it has, and anything computed from their result is reported too.
/// The animation and scroll proxies are handled by their own steps and are left alone here.
/// Contains no engine types so it can be unit tested.
/// </summary>
internal static class ProxyFolder
{
    private const string SourceVar1Key = "srcvar1";
    private const string SourceVar2Key = "srcvar2";

    private static readonly HashSet<string> HandledElsewhere = new() { "animatedtexture", "materialmodifyanimated", "texturescroll" };

    private static readonly HashSet<string> TimeDriven = new() { "sine", "linearramp", "uniformnoise", "gaussiannoise" };

    private static readonly HashSet<string> GameDriven = new() { "playerproximity", "entityrandom", "waterlod" };

    /// <summary>
    /// Folds the proxies of <paramref name="material"/> in file order, once per material (a second call does nothing).
    /// </summary>
    public static ProxyReport Apply(Vmt material)
    {
        var report = new ProxyReport();
        if (material.ProxiesApplied)
        {
            return report;
        }

        material.ProxiesApplied = true;

        Kv1Block proxies = material.Data.GetBlock("proxies");
        if (proxies == null)
        {
            return report;
        }

        var dynamic = new HashSet<string>();
        foreach (Kv1Entry proxy in proxies.Entries)
        {
            if (!proxy.IsBlock || HandledElsewhere.Contains(proxy.Key))
            {
                continue;
            }

            proxy.Block.TryGetValue("resultvar", out string resultText);
            string result = Variable(resultText);

            string unsupported = UnsupportedReason(proxy.Key);
            if (unsupported == null)
            {
                unsupported = TryFold(material, proxy, result, dynamic, report);
            }

            if (unsupported != null)
            {
                report.Unsupported.Add($"Proxy {proxy.Key}{Describe(result)}: {unsupported}; the value in the material is used");
                if (result != null)
                {
                    dynamic.Add(result);
                }
            }
        }

        return report;
    }

    private static string Describe(string result) => result == null ? string.Empty : $" ({result})";

    private static string Variable(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToLowerInvariant();

    private static string UnsupportedReason(string name)
    {
        if (TimeDriven.Contains(name))
        {
            return "changes over time and has no static value";
        }

        if (GameDriven.Contains(name))
        {
            return "depends on the game at run time";
        }

        return IsFoldable(name) ? null : "not supported";
    }

    private static bool IsFoldable(string name) => name is "equals" or "add" or "subtract" or "multiply" or "divide"
        or "abs" or "clamp" or "lessorequal" or "selectfirstifnonzero";

    /// <summary>Returns null when the proxy was folded, otherwise the reason it was not.</summary>
    private static string TryFold(Vmt material, Kv1Entry proxy, string result, HashSet<string> dynamic, ProxyReport report)
    {
        if (result == null || !result.StartsWith("$", StringComparison.Ordinal))
        {
            return "has no result variable";
        }

        string name = proxy.Key;
        Kv1Block block = proxy.Block;
        bool existed = material.Data.Contains(result);

        string problem = null;
        float[] Operand(string key) => Resolve(material, block, key, dynamic, ref problem);

        float[] value = null;
        switch (name)
        {
            case "equals":
                value = Operand(SourceVar1Key);
                break;
            case "abs":
                value = Map(Operand(SourceVar1Key), MathF.Abs);
                break;
            case "add":
                value = Combine(Operand(SourceVar1Key), Operand(SourceVar2Key), (a, b) => a + b, ref problem);
                break;
            case "subtract":
                value = Combine(Operand(SourceVar1Key), Operand(SourceVar2Key), (a, b) => a - b, ref problem);
                break;
            case "multiply":
                value = Combine(Operand(SourceVar1Key), Operand(SourceVar2Key), (a, b) => a * b, ref problem);
                break;
            case "divide":
                float[] divisor = Operand(SourceVar2Key);
                if (divisor != null && divisor.Any(component => component == 0f))
                {
                    problem ??= "divides by zero";
                    break;
                }

                value = Combine(Operand(SourceVar1Key), divisor, (a, b) => a / b, ref problem);
                break;
            case "clamp":
                float[] min = Operand("min");
                float[] max = Operand("max");
                value = Combine(Combine(Operand(SourceVar1Key), min, MathF.Max, ref problem), max, MathF.Min, ref problem);
                break;
            case "lessorequal":
                float[] left = Operand(SourceVar1Key);
                float[] right = Operand(SourceVar2Key);
                float[] ifLessOrEqual = Operand("lessequalvar");
                float[] ifGreater = Operand("greatervar");
                if (left != null && right != null && ifLessOrEqual != null && ifGreater != null)
                {
                    value = left[0] <= right[0] ? ifLessOrEqual : ifGreater;
                }

                break;
            case "selectfirstifnonzero":
                float[] first = Operand(SourceVar1Key);
                float[] second = Operand(SourceVar2Key);
                if (first != null && second != null)
                {
                    value = first[0] != 0f ? first : second;
                }

                break;
        }

        if (value == null)
        {
            return problem ?? "an input is missing";
        }

        string text = Format(value);
        material.Data.Set(result, text);
        if (!existed)
        {
            material.MarkRead(result);
        }

        report.Folded.Add($"Proxy {name}: {result} = {text}");
        return null;
    }

    /// <summary>
    /// A proxy input: a number, a vector, or a "$variable" of the material. Sets <paramref name="problem"/> and returns
    /// null when it cannot be known.
    /// </summary>
    private static float[] Resolve(Vmt material, Kv1Block block, string key, HashSet<string> dynamic, ref string problem)
    {
        if (!block.TryGetValue(key, out string raw) || string.IsNullOrWhiteSpace(raw))
        {
            problem ??= $"{key} is missing";
            return null;
        }

        raw = raw.Trim();
        if (raw.StartsWith("$", StringComparison.Ordinal))
        {
            string variable = raw.ToLowerInvariant();
            if (dynamic.Contains(variable))
            {
                problem ??= $"{variable} is not constant";
                return null;
            }

            if (!material.Data.TryGetValue(variable, out string stored))
            {
                problem ??= $"{variable} is not set";
                return null;
            }

            material.MarkRead(variable);
            raw = stored;
        }

        if (!VmtVector.TryParse(raw, out VmtVector vector))
        {
            problem ??= $"{key} '{raw}' is not a number";
            return null;
        }

        float divisor = vector.IsByteRange ? 255f : 1f;
        return vector.Values.Select(component => component / divisor).ToArray();
    }

    private static float[] Map(float[] value, Func<float, float> map) => value?.Select(map).ToArray();

    /// <summary>Componentwise; a single value is repeated for a vector, other size mismatches cannot be folded.</summary>
    private static float[] Combine(float[] a, float[] b, Func<float, float, float> operation, ref string problem)
    {
        if (a == null || b == null)
        {
            return null;
        }

        if (a.Length != b.Length && a.Length != 1 && b.Length != 1)
        {
            problem ??= "the vectors differ in size";
            return null;
        }

        int length = Math.Max(a.Length, b.Length);
        var result = new float[length];
        for (int i = 0; i < length; i++)
        {
            result[i] = operation(a[a.Length == 1 ? 0 : i], b[b.Length == 1 ? 0 : i]);
        }

        return result;
    }

    private static string Format(float[] value)
    {
        string[] parts = value.Select(component => component.ToString("0.######", CultureInfo.InvariantCulture)).ToArray();
        return parts.Length == 1 ? parts[0] : "[" + string.Join(" ", parts) + "]";
    }
}
