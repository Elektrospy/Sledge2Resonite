using System;
using System.Text.RegularExpressions;

namespace Sledge2Resonite.Preprocessing;

/// <summary>
/// Cleans up a VMT file so the Valve KeyValues parser can read it.
/// Does not touch the source file, only returns a cleaned copy of the text.
/// </summary>
internal static class VmtPreprocessor
{
    private const RegexOptions Multiline = RegexOptions.Multiline;

    // "  // comment" up to the end of the line
    private static readonly Regex LineComment = new(@"\s*//.+?\n", Multiline);

    // Normalizes `key value` pairs to `"key" "value"`
    private static readonly Regex KeyValuePair =
        new(@"(?:""?([^\s""]+)""?[\r\t\f ]+""?([^{/\n\s][^\n]*?)""?\s*\n)", Multiline);

    private static readonly Regex BlankLines = new(@"^\s*$[\r\n]*", Multiline);

    // A quoted object name followed by its opening brace on the next line
    private static readonly Regex ObjectHeader = new(@"""(.*?)""\s*\n\s*\{", Multiline);

    public static bool TryPreprocess(string input, out string result)
    {
        result = string.Empty;

        if (string.IsNullOrEmpty(input))
        {
            ModLog.Error("Invalid file string supplied to VmtPreprocessor");
            return false;
        }

        try
        {
            string text = input.ToLower();

            text = LineComment.Replace(text, Environment.NewLine);
            text = KeyValuePair.Replace(text, "\"$1\" \"$2\"\n");
            text = BlankLines.Replace(text, string.Empty);
            text = text.Replace("\"\"{", "\"{");
            text = text.Replace("}\"\"", "}\"");
            text = text.Replace("\\", "/");
            text = text.Replace(".vtf", string.Empty);
            text = ObjectHeader.Replace(text, "$1\n{");

            result = text;
            return true;
        }
        catch (Exception ex)
        {
            ModLog.Error($"VMT preprocessing failed: {ex.Message}");
            return false;
        }
    }
}
