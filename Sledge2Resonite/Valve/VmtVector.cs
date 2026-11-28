using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sledge2Resonite.Valve;

/// <summary>
/// A vector or color value from a VMT. Braces mean 0-255 integers, brackets and bare numbers mean floats:
/// <c>{255 128 0}</c> is orange while <c>[1 1 1]</c> is white.
/// </summary>
internal readonly struct VmtVector
{
    private static readonly Regex FirstNumberPattern = new(@"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?");

    public VmtVector(float[] values, bool isByteRange)
    {
        Values = values;
        IsByteRange = isByteRange;
    }

    public float[] Values { get; }

    /// <summary>True for <c>{ }</c> syntax, where components are 0-255.</summary>
    public bool IsByteRange { get; }

    public static bool TryParse(string raw, out VmtVector vector)
    {
        vector = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        raw = raw.Trim();
        bool isByteRange = raw[0] == '{';

        // Hand-authored values are padded (" [1 .8 .4]") or miss a closing bracket, so strip loosely.
        string inner = raw.Trim('{', '}', '[', ']').Trim();
        string[] parts = inner.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        var values = new float[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!TryParseNumber(parts[i], out values[i]))
            {
                return false;
            }
        }

        vector = new VmtVector(values, isByteRange);
        return true;
    }

    /// <summary>
    /// Parses a number, tolerating the typos found in shipped materials (a stray backtick in ".4`").
    /// </summary>
    public static bool TryParseNumber(string text, out float value)
    {
        if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        Match match = FirstNumberPattern.Match(text);
        if (match.Success)
        {
            return float.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        value = 0f;
        return false;
    }

    /// <summary>
    /// Returns exactly <paramref name="length"/> components in the 0-1 range. A single value is
    /// broadcast to grayscale, and missing components are filled with <paramref name="filler"/>.
    /// </summary>
    public float[] ToUnitRange(int length, float filler = 1f)
    {
        float divisor = IsByteRange ? 255f : 1f;
        float[] source = Values.Select(value => value / divisor).ToArray();

        if (source.Length == 1)
        {
            source = Enumerable.Repeat(source[0], Math.Min(length, 3)).ToArray();
        }

        var result = new float[length];
        for (int i = 0; i < length; i++)
        {
            result[i] = i < source.Length ? source[i] : filler;
        }

        return result;
    }
}
