using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Sledge2Resonite.Pcf;

/// <summary>
/// Counts which functions and parameters a set of particle files uses (design document, stage 17b). The counts say which
/// functions are worth a mapping rule first, and with <c>isSupported</c> how much of the real content is covered. Engine free.
/// </summary>
internal sealed class PcfStatistics
{
    private readonly Dictionary<(string List, string Name), FunctionUse> uses = new();
    private readonly Func<string, string, bool> mappedPredicate;

    /// <summary>Initializes function-usage statistics with a predicate for mapped functions.</summary>
    /// <param name="isSupported">Whether a rule exists for a function of a list (list, name); null counts everything as unsupported.</param>
    public PcfStatistics(Func<string, string, bool> isSupported = null)
    {
        this.mappedPredicate = isSupported ?? ((_, _) => false);
    }

    public sealed class FunctionUse
    {
        public string List { get; init; }

        public string Name { get; init; }

        public int Count { get; internal set; }

        public HashSet<string> Files { get; } = [];

#pragma warning disable IDE0028 // A collection expression would lose the case-insensitive comparer.
        public Dictionary<string, int> Parameters { get; } = new(StringComparer.OrdinalIgnoreCase);
#pragma warning restore IDE0028
    }

    public int Files { get; private set; }

    public int Systems { get; private set; }

    public int Materials => materials.Count;

#pragma warning disable IDE0028 // A collection expression would lose the case-insensitive comparer.
    private readonly HashSet<string> materials = new(StringComparer.OrdinalIgnoreCase);
#pragma warning restore IDE0028

    /// <summary>The names of the files that could not be read, with the reason, as given to <see cref="AddFailure"/>.</summary>
    public List<string> Failures { get; } = [];

    public void Add(string fileName, PcfFile file)
    {
        Files++;
        foreach (PcfSystem system in file.Systems)
        {
            Systems++;
            if (!string.IsNullOrEmpty(system.Material))
            {
                materials.Add(system.Material);
            }

            Count(fileName, PcfLists.Initializers, system.Initializers);
            Count(fileName, PcfLists.Operators, system.Operators);
            Count(fileName, PcfLists.Emitters, system.Emitters);
            Count(fileName, PcfLists.Renderers, system.Renderers);
            Count(fileName, PcfLists.Forces, system.Forces);
            Count(fileName, PcfLists.Constraints, system.Constraints);
        }
    }

    public void AddFailure(string fileName, string reason) => Failures.Add($"{fileName}: {reason}");

    private void Count(string fileName, string list, IReadOnlyList<PcfFunction> functions)
    {
        foreach (PcfFunction function in functions)
        {
            if (!uses.TryGetValue((list, function.Name), out FunctionUse use))
            {
                use = new FunctionUse { List = list, Name = function.Name };
                uses[(list, function.Name)] = use;
            }

            use.Count++;
            use.Files.Add(fileName);
            foreach (string parameter in function.ParameterNames)
            {
                use.Parameters[parameter] = use.Parameters.GetValueOrDefault(parameter) + 1;
            }
        }
    }

    /// <summary>The functions used, most used first (ties by list and name, so the output is stable).</summary>
    public IReadOnlyList<FunctionUse> ByCount() =>
        uses.Values.OrderByDescending(u => u.Count).ThenBy(u => u.List, StringComparer.Ordinal).ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The share of all function uses that have a mapping rule, 0 to 1 (1 when there are no functions).</summary>
    public double Coverage()
    {
        int total = uses.Values.Sum(u => u.Count);
        if (total == 0)
        {
            return 1d;
        }

        return uses.Values.Where(u => mappedPredicate(u.List, u.Name)).Sum(u => u.Count) / (double)total;
    }

    /// <summary>A text report: totals, coverage, then every function with its count, files, support and parameters.</summary>
    public string Describe(int maxFunctions = 60, int maxParameters = 12)
    {
        var text = new StringBuilder();
        text.AppendLine($"{Files} files, {Systems} systems, {Materials} materials, {uses.Values.Sum(u => u.Count)} function uses, {uses.Count} different functions");
        text.AppendLine($"Covered by a mapping rule: {Coverage():P0} of the function uses");
        foreach (FunctionUse use in ByCount().Take(maxFunctions))
        {
            string state = mappedPredicate(use.List, use.Name) ? "mapped" : "no rule";
            text.AppendLine($"{use.Count,6}  {use.List}/{use.Name}  [{state}, {use.Files.Count} files]");
            if (use.Parameters.Count > 0)
            {
                IEnumerable<string> parameters = use.Parameters.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
                    .Take(maxParameters).Select(p => $"{p.Key} x{p.Value}");
                string more = use.Parameters.Count > maxParameters ? $", {use.Parameters.Count - maxParameters} more" : string.Empty;
                text.AppendLine($"          {string.Join(", ", parameters)}{more}");
            }
        }

        if (uses.Count > maxFunctions)
        {
            text.AppendLine($"... {uses.Count - maxFunctions} more functions");
        }

        foreach (string failure in Failures)
        {
            text.AppendLine($"Not read: {failure}");
        }

        return text.ToString();
    }
}

/// <summary>The names of the function lists of a particle system, as the stages 17b and 17c use them.</summary>
internal static class PcfLists
{
    public const string Initializers = "initializers";
    public const string Operators = "operators";
    public const string Emitters = "emitters";
    public const string Renderers = "renderers";
    public const string Forces = "forces";
    public const string Constraints = "constraints";
}

/// <summary>A readable listing of one particle file, for the dump tool and for bug reports.</summary>
internal static class PcfDump
{
    public static string Describe(PcfFile file)
    {
        var text = new StringBuilder();
        IReadOnlyList<PcfSystem> roots = file.RootSystems();
        text.AppendLine($"{file.Systems.Count} systems, {roots.Count} of them roots");
        foreach (PcfSystem system in file.Systems)
        {
            text.AppendLine($"{system.Name}  material={system.Material ?? "-"}  max={system.MaxParticles}  radius={system.Radius:0.##}");
            Section(text, "initializers", system.Initializers);
            Section(text, "operators", system.Operators);
            Section(text, "emitters", system.Emitters);
            Section(text, "renderers", system.Renderers);
            Section(text, "forces", system.Forces);
            Section(text, "constraints", system.Constraints);
            foreach (PcfChild child in file.ChildrenOf(system))
            {
                text.AppendLine($"    child {child.System.Name} after {child.Delay:0.##} s");
            }
        }

        return text.ToString();
    }

    private static void Section(StringBuilder text, string title, IReadOnlyList<PcfFunction> functions)
    {
        foreach (PcfFunction function in functions)
        {
            string parameters = string.Join(", ", function.ParameterNames);
            text.AppendLine(parameters.Length == 0 ? $"    {title}/{function.Name}" : $"    {title}/{function.Name}: {parameters}");
        }
    }
}
