using System.Globalization;
using System.Text.RegularExpressions;

namespace Sledge2Resonite.Utilities;

/// <summary>
/// Converts Valve style number lists ("{255 128 0}" or "[1 0.5 0]") into the
/// "[a;b;c]" format expected by the engine's vector parsers.
/// </summary>
internal static class ValveNumberFormat
{
    private static readonly Regex NumberPattern = new(@"-?\d+\.?\d*");

    // Spaces right after an opening bracket or right before a closing bracket.
    private static readonly Regex BracketPaddingPattern = new("((?<=([[]))[ ]*)|([ ]*(?=([]])))");

    // Whitespace between numbers.
    private static readonly Regex NumberSeparatorPattern = new("[ \t]+");

    /// <summary>
    /// Normalizes a Valve number list. Lists without a decimal point are treated as 0-255 colors
    /// and scaled down to 0-1.
    /// </summary>
    public static string Normalize(string valveValue)
    {
        string text = valveValue.Replace("{", "[").Replace("}", "]").Trim();
        text = BracketPaddingPattern.Replace(text, string.Empty);
        text = NumberSeparatorPattern.Replace(text, ";");

        return text.Contains('.') ? text : DivideNumbersBy255(text);
    }

    public static string DivideNumbersBy255(string input) =>
        NumberPattern.Replace(input, match =>
        {
            float value = float.Parse(match.Value, CultureInfo.InvariantCulture);
            return (value / 255f).ToString(CultureInfo.InvariantCulture);
        });
}
