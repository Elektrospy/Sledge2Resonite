using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Sledge2Resonite.Valve;

internal enum Kv1TokenKind
{
    String,
    Open,
    Close,
    Condition,
    End,
}

internal readonly record struct Kv1Token(Kv1TokenKind Kind, string Text, int Line, bool Quoted);

/// <summary>
/// Splits KeyValues text into tokens. Tolerant like Source: damage is reported and skipped, never fatal.
/// </summary>
/// <remarks>
/// Escape sequences are not processed, because VMT paths are full of backslashes (models\props\x).
/// An unquoted <c>[1 1 1]</c> is a value, while <c>[$WIN32]</c> is a condition.
/// </remarks>
internal static class Kv1Lexer
{
    /// <summary>
    /// Newlines a quoted string may span before it is considered unterminated. Real content needs at
    /// most one, and an unmatched quote would otherwise swallow everything up to the next one.
    /// </summary>
    private const int MaxStringLines = 4;

    private static readonly Regex NumberPattern = new(@"^[-+]?(\d+\.?\d*|\.\d+)$");

    public static bool IsNumeric(string text) => NumberPattern.IsMatch(text);

    public static List<Kv1Token> Tokenize(string text, string source, List<string> diagnostics)
    {
        var tokens = new List<Kv1Token>();
        int i = 0;
        int line = 1;

        while (i < text.Length)
        {
            char c = text[i];

            if (c == '\n')
            {
                line++;
                i++;
            }
            else if (char.IsWhiteSpace(c) || c == '\0' || c == '\uFEFF')
            {
                i++;
            }
            else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                i = SkipLine(text, i);
            }
            else if (c == '"')
            {
                i = ReadQuoted(text, i, ref line, tokens, source, diagnostics);
            }
            else if (c == '{')
            {
                tokens.Add(new Kv1Token(Kv1TokenKind.Open, "{", line, false));
                i++;
            }
            else if (c == '}')
            {
                tokens.Add(new Kv1Token(Kv1TokenKind.Close, "}", line, false));
                i++;
            }
            else if (c == '[')
            {
                i = ReadBracket(text, i, line, tokens);
            }
            else
            {
                i = ReadBare(text, i, line, tokens);
            }
        }

        tokens.Add(new Kv1Token(Kv1TokenKind.End, string.Empty, line, false));
        return tokens;
    }

    private static int SkipLine(string text, int index)
    {
        int end = text.IndexOf('\n', index);
        return end < 0 ? text.Length : end;
    }

    private static int ReadQuoted(string text, int start, ref int line, List<Kv1Token> tokens,
        string source, List<string> diagnostics)
    {
        int close = text.IndexOf('"', start + 1);
        bool unterminated = close < 0 || CountNewlines(text, start, close) > MaxStringLines;

        if (unterminated)
        {
            int endOfLine = SkipLine(text, start);
            string recovered = text.Substring(start + 1, endOfLine - start - 1).TrimEnd('\r');
            diagnostics.Add($"{source}:{line}: unterminated quote, kept '{recovered}'");
            tokens.Add(new Kv1Token(Kv1TokenKind.String, recovered, line, true));
            return endOfLine;
        }

        string content = text.Substring(start + 1, close - start - 1);
        tokens.Add(new Kv1Token(Kv1TokenKind.String, content, line, true));
        line += CountNewlines(text, start, close);
        return close + 1;
    }

    /// <summary>
    /// "[...]" is either a condition or a value such as "[1 .8 .4]". It is a value when everything
    /// inside is a number.
    /// </summary>
    private static int ReadBracket(string text, int start, int line, List<Kv1Token> tokens)
    {
        int close = text.IndexOf(']', start);
        int endOfLine = text.IndexOf('\n', start);
        if (close < 0 || (endOfLine >= 0 && endOfLine < close))
        {
            return ReadBare(text, start, line, tokens);
        }

        string content = text.Substring(start + 1, close - start - 1);
        string[] parts = content.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length > 0 && parts.All(IsNumeric))
        {
            tokens.Add(new Kv1Token(Kv1TokenKind.String, text.Substring(start, close - start + 1), line, false));
        }
        else
        {
            tokens.Add(new Kv1Token(Kv1TokenKind.Condition, content.Trim(), line, false));
        }

        return close + 1;
    }

    private static int ReadBare(string text, int start, int line, List<Kv1Token> tokens)
    {
        int i = start;
        while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '"' && text[i] != '{' && text[i] != '}')
        {
            i++;
        }

        if (i == start)
        {
            i++;
        }

        tokens.Add(new Kv1Token(Kv1TokenKind.String, text.Substring(start, i - start), line, false));
        return i;
    }

    private static int CountNewlines(string text, int from, int to)
    {
        int count = 0;
        for (int i = from; i < to; i++)
        {
            if (text[i] == '\n')
            {
                count++;
            }
        }

        return count;
    }
}
