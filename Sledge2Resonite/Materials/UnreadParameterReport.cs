using Sledge2Resonite.Valve;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Lists the parameters of a material that no converter consumed. It shows what is left to support and makes
/// a regression visible: a parameter that used to be converted and is not any more turns up here.
/// Contains no engine types so it can be unit tested.
/// </summary>
internal static class UnreadParameterReport
{
    /// <summary>Most keys named in one line, so a material with dozens of parameters stays readable.</summary>
    public const int MaxListed = 30;

    /// <summary>
    /// Parameters that carry nothing a Resonite material could use (physics surface, engine flags), so they
    /// are not worth a line in the report. Everything starting with "%" is a compile tool flag and ignored too.
    /// </summary>
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "$surfaceprop", "$surfaceprop2", "$model", "$flags", "$flags2", "$flags_defined", "$flags2_defined",
    };

    public static bool IsIgnored(string key) =>
        string.IsNullOrEmpty(key) || key.StartsWith("%", StringComparison.Ordinal) || Ignored.Contains(key);

    /// <summary>The unread parameters worth reporting, in the order of the file.</summary>
    public static IReadOnlyList<string> Find(Vmt material) =>
        material.UnreadKeys.Where(key => !IsIgnored(key)).ToList();

    /// <summary>
    /// One log line naming the parameters nothing consumed, or null when there are none.
    /// Call it after the conversion has run, before that everything is unread.
    /// </summary>
    public static string Describe(Vmt material, string materialName)
    {
        IReadOnlyList<string> keys = Find(material);
        if (keys.Count == 0)
        {
            return null;
        }

        string listed = string.Join(", ", keys.Take(MaxListed));
        string more = keys.Count > MaxListed ? $" and {keys.Count - MaxListed} more" : string.Empty;
        string noun = keys.Count == 1 ? "parameter" : "parameters";
        return $"Material '{materialName}' ({material.Shader}): {keys.Count} {noun} not converted: {listed}{more}";
    }
}
