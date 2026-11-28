using System.Collections.Generic;

namespace Sledge2Resonite.Valve;

internal sealed class Kv1Document
{
    public Kv1Document(Kv1Block root, List<string> diagnostics)
    {
        Root = root;
        Diagnostics = diagnostics;
    }

    /// <summary>A block holding the top level entries, e.g. the single shader block of a VMT.</summary>
    public Kv1Block Root { get; }

    public List<string> Diagnostics { get; }
}

/// <summary>
/// Builds a <see cref="Kv1Document"/> from KeyValues text.
/// <code>pair := key (value | '{' block '}') condition?</code>
/// Conditions are resolved while parsing. Damaged input is reported in the diagnostics and skipped.
/// </summary>
internal static class Kv1Parser
{
    private const int MaxDepth = 64;

    public static Kv1Document Parse(string text, string source, ConditionContext conditions)
    {
        var diagnostics = new List<string>();
        List<Kv1Token> tokens = Kv1Lexer.Tokenize(text, source, diagnostics);

        int position = 0;
        Kv1Block root = ParseBlock(tokens, ref position, 0, isRoot: true, source, conditions, diagnostics);
        return new Kv1Document(root, diagnostics);
    }

    private static Kv1Block ParseBlock(List<Kv1Token> tokens, ref int position, int depth, bool isRoot,
        string source, ConditionContext conditions, List<string> diagnostics)
    {
        var block = new Kv1Block();

        if (depth > MaxDepth)
        {
            diagnostics.Add($"{source}: nesting deeper than {MaxDepth}, giving up");
            position = tokens.Count - 1;
            return block;
        }

        while (position < tokens.Count)
        {
            Kv1Token token = tokens[position];

            if (token.Kind == Kv1TokenKind.End)
            {
                if (!isRoot)
                {
                    diagnostics.Add($"{source}:{token.Line}: missing '}}' at end of file");
                }

                break;
            }

            if (token.Kind == Kv1TokenKind.Close)
            {
                position++;
                if (isRoot)
                {
                    diagnostics.Add($"{source}:{token.Line}: unmatched '}}'");
                    continue;
                }

                return block;
            }

            if (token.Kind == Kv1TokenKind.Open)
            {
                diagnostics.Add($"{source}:{token.Line}: '{{' without a key, block skipped");
                position++;
                ParseBlock(tokens, ref position, depth + 1, false, source, conditions, diagnostics);
                continue;
            }

            if (token.Kind == Kv1TokenKind.Condition)
            {
                diagnostics.Add($"{source}:{token.Line}: stray condition [{token.Text}]");
                position++;
                continue;
            }

            ParsePair(tokens, ref position, block, depth, source, conditions, diagnostics);
        }

        return block;
    }

    private static void ParsePair(List<Kv1Token> tokens, ref int position, Kv1Block block, int depth,
        string source, ConditionContext conditions, List<string> diagnostics)
    {
        Kv1Token keyToken = tokens[position++];
        bool keep = true;

        // A condition may sit between the key and its value.
        if (tokens[position].Kind == Kv1TokenKind.Condition)
        {
            keep &= Evaluate(tokens[position++].Text, source, keyToken.Line, conditions, diagnostics);
        }

        Kv1Token next = tokens[position];

        if (next.Kind == Kv1TokenKind.Open)
        {
            position++;
            Kv1Block child = ParseBlock(tokens, ref position, depth + 1, false, source, conditions, diagnostics);
            keep &= ReadTrailingCondition(tokens, ref position, source, keyToken.Line, conditions, diagnostics);
            if (keep)
            {
                block.Add(keyToken.Text, child);
            }

            return;
        }

        if (next.Kind != Kv1TokenKind.String)
        {
            diagnostics.Add($"{source}:{keyToken.Line}: key '{keyToken.Text}' has no value");
            return;
        }

        position++;
        string value = next.Text;

        // `"$color2" .25 .25 .25` is one vector, while `$model 1 "$basetexture" "x"` is two pairs:
        // only unquoted numbers on the same line fold into the value.
        if (!next.Quoted && Kv1Lexer.IsNumeric(value))
        {
            while (position < tokens.Count
                && tokens[position].Kind == Kv1TokenKind.String
                && !tokens[position].Quoted
                && tokens[position].Line == next.Line
                && Kv1Lexer.IsNumeric(tokens[position].Text))
            {
                value += " " + tokens[position].Text;
                position++;
            }
        }

        keep &= ReadTrailingCondition(tokens, ref position, source, keyToken.Line, conditions, diagnostics);
        if (keep)
        {
            block.Add(keyToken.Text, value);
        }
    }

    private static bool ReadTrailingCondition(List<Kv1Token> tokens, ref int position, string source, int line,
        ConditionContext conditions, List<string> diagnostics)
    {
        if (tokens[position].Kind != Kv1TokenKind.Condition)
        {
            return true;
        }

        return Evaluate(tokens[position++].Text, source, line, conditions, diagnostics);
    }

    private static bool Evaluate(string condition, string source, int line, ConditionContext conditions,
        List<string> diagnostics)
    {
        bool result = conditions.Evaluate(condition, out string error);
        if (error != null)
        {
            diagnostics.Add($"{source}:{line}: {error}");
        }

        return result;
    }
}
