using Elements.Core;
using System.Globalization;

namespace Sledge2Resonite.Utilities;

/// <summary>
/// Parses vector values from VMT properties.
/// </summary>
internal static class ValveVectorParser
{
    public static bool TryParseFloat2(string valveValue, out float2 result)
    {
        string normalized = ValveNumberFormat.Normalize(valveValue);

        // Kept from the original implementation: integer-only results are scaled once more.
        if (!normalized.Contains('.'))
        {
            normalized = ValveNumberFormat.DivideNumbersBy255(normalized);
        }

        result = float2.Parse(normalized, CultureInfo.InvariantCulture);
        return true;
    }

    public static bool TryParseFloat3(string valveValue, out float3 result)
    {
        string normalized = ValveNumberFormat.Normalize(valveValue);
        result = float3.Parse(normalized, CultureInfo.InvariantCulture);
        return true;
    }
}
