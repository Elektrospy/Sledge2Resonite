using System.Collections.Generic;

namespace Sledge2Resonite.Pcf;

/// <summary>The rules of the import dialog for particle files (design document, stage 17g). Engine free.</summary>
internal static class PcfDialogRules
{
    /// <summary>All effects the user can choose from: the roots, or what the name filter matches. The limit does not apply.</summary>
    public static IReadOnlyList<PcfSystem> Candidates(PcfFile file, string filter) => PcfSelection.Select(file, filter, 0).Roots;

    /// <summary>There is only something to ask about with more than one candidate.</summary>
    public static bool NeedsDialog(int candidates, bool enabled) => enabled && candidates > 1;

    /// <summary>Whether the checkbox at <paramref name="index"/> starts ticked. A limit of 0 or less ticks all.</summary>
    public static bool StartsTicked(int index, int limit) => limit <= 0 || index < limit;
}
