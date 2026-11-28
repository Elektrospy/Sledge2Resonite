using System;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Valve;

/// <summary>
/// Evaluates the conditions used in materials: <c>[$WIN32]</c> suffixes, <c>&gt;=dx90</c> blocks and
/// <c>!gameconsole?$phong</c> key prefixes. Supports <c>!</c>, <c>&amp;&amp;</c>, <c>||</c> and parentheses.
/// Unknown symbols are false, as in Source with the convar unset.
/// </summary>
/// <remarks>
/// The symbol table is modelled on SourceIO (MIT). It deliberately describes a Windows PC with a
/// modern GPU: the flags select a content branch, and imports always want the PC one.
/// </remarks>
internal sealed class ConditionContext
{
    private static readonly Dictionary<string, bool> DefaultSymbols = new(StringComparer.OrdinalIgnoreCase)
    {
        ["$win32"] = true,
        ["$windows"] = true,
        ["$x360"] = false,
        ["$ps3"] = false,
        ["$osx"] = false,
        ["$linux"] = false,
        ["$posix"] = false,
        ["$mobile"] = false,
        ["$lowfill"] = false,
        ["$gl"] = false,
        [">=dx90"] = true,
        [">=dx90_20b"] = true,
        ["<dx90_20b"] = false,
        ["<dx90"] = false,
        [">=dx80"] = true,
        ["<dx80"] = false,
        [">dx80"] = true,
        [">=dx70"] = true,
        ["<dx70"] = false,
        ["gpu>=1"] = true,
        ["gpu>=2"] = true,
        ["gpu>=3"] = true,
        ["gpu>1"] = true,
        ["gpu>2"] = true,
        ["gpu<1"] = false,
        ["gpu<2"] = false,
        ["gpu<3"] = false,
        ["360"] = false,
        ["ps3"] = false,
        ["sonyps3"] = false,
        ["gameconsole"] = false,
        ["lowfill"] = false,
        ["srgb"] = true,
        ["srgb_pc"] = true,
    };

    public static ConditionContext Default { get; } = new();

    public bool TryGetSymbol(string symbol, out bool value) => DefaultSymbols.TryGetValue(symbol, out value);

    /// <summary>
    /// True when every symbol in the expression is modelled. Checked before treating a key such as
    /// <c>x?y</c> as a conditional, so ordinary keys that merely contain a "?" are left alone.
    /// </summary>
    public bool IsFullyKnown(string expression)
    {
        List<string> tokens;
        try
        {
            tokens = Tokenize(expression);
        }
        catch (ConditionSyntaxException)
        {
            return false;
        }

        return tokens.Count > 0
            && tokens.All(token => IsOperator(token) || DefaultSymbols.ContainsKey(token));
    }

    /// <summary>
    /// Evaluates the expression. When it cannot be parsed the result is true and <paramref name="error"/>
    /// is set, because not understanding a condition is no reason to drop data.
    /// </summary>
    public bool Evaluate(string expression, out string error)
    {
        error = null;
        try
        {
            List<string> tokens = Tokenize(expression);
            if (tokens.Count == 0)
            {
                error = "empty condition";
                return true;
            }

            int index = 0;
            bool value = ParseOr(tokens, ref index);
            if (index != tokens.Count)
            {
                error = $"trailing tokens in condition '{expression}'";
                return true;
            }

            return value;
        }
        catch (ConditionSyntaxException ex)
        {
            error = ex.Message;
            return true;
        }
    }

    private bool ParseOr(List<string> tokens, ref int index)
    {
        bool value = ParseAnd(tokens, ref index);
        while (index < tokens.Count && tokens[index] == "||")
        {
            index++;
            bool rhs = ParseAnd(tokens, ref index);
            value = value || rhs;
        }

        return value;
    }

    private bool ParseAnd(List<string> tokens, ref int index)
    {
        bool value = ParseUnary(tokens, ref index);
        while (index < tokens.Count && tokens[index] == "&&")
        {
            index++;
            bool rhs = ParseUnary(tokens, ref index);
            value = value && rhs;
        }

        return value;
    }

    private bool ParseUnary(List<string> tokens, ref int index)
    {
        if (index >= tokens.Count)
        {
            throw new ConditionSyntaxException("unexpected end of condition");
        }

        string token = tokens[index];
        if (token == "!")
        {
            index++;
            return !ParseUnary(tokens, ref index);
        }

        if (token == "(")
        {
            index++;
            bool value = ParseOr(tokens, ref index);
            if (index >= tokens.Count || tokens[index] != ")")
            {
                throw new ConditionSyntaxException("missing ')' in condition");
            }

            index++;
            return value;
        }

        if (token is "||" or "&&" or ")")
        {
            throw new ConditionSyntaxException($"unexpected '{token}' in condition");
        }

        index++;
        return DefaultSymbols.TryGetValue(token, out bool symbol) && symbol;
    }

    private static bool IsOperator(string token) => token is "!" or "(" or ")" or "||" or "&&";

    /// <summary>
    /// Splits into symbols and operators. Comparison characters stay glued to their word,
    /// so <c>&gt;=dx90</c> and <c>gpu&gt;=1</c> are single symbols.
    /// </summary>
    private static List<string> Tokenize(string expression)
    {
        var tokens = new List<string>();
        int i = 0;
        while (i < expression.Length)
        {
            char c = expression[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (StartsWith(expression, i, "||") || StartsWith(expression, i, "&&"))
            {
                tokens.Add(expression.Substring(i, 2));
                i += 2;
            }
            else if (c is '(' or ')')
            {
                tokens.Add(c.ToString());
                i++;
            }
            else if (c == '!')
            {
                if (StartsWith(expression, i, "!="))
                {
                    int start = i;
                    while (i < expression.Length && !char.IsWhiteSpace(expression[i]) && "()|&".IndexOf(expression[i]) < 0)
                    {
                        i++;
                    }

                    tokens.Add(expression.Substring(start, i - start));
                }
                else
                {
                    tokens.Add("!");
                    i++;
                }
            }
            else
            {
                int start = i;
                while (i < expression.Length
                    && !char.IsWhiteSpace(expression[i])
                    && "()!".IndexOf(expression[i]) < 0
                    && !StartsWith(expression, i, "||")
                    && !StartsWith(expression, i, "&&"))
                {
                    i++;
                }

                if (i == start)
                {
                    i++;
                }

                tokens.Add(expression.Substring(start, i - start));
            }
        }

        return tokens;
    }

    private static bool StartsWith(string text, int index, string value) =>
        string.CompareOrdinal(text, index, value, 0, value.Length) == 0;

    private sealed class ConditionSyntaxException : Exception
    {
        public ConditionSyntaxException(string message) : base(message)
        {
        }
    }
}
