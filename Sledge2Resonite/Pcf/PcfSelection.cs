using System;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Pcf;

/// <summary>Which effects of a particle file are imported: <see cref="Roots"/>, and how many matched but were left out by the limit.</summary>
internal sealed record PcfSelectionResult(IReadOnlyList<PcfSystem> Roots, int Matching)
{
    public int LeftOut => Matching - Roots.Count;
}

/// <summary>
/// Chooses the effects to import from a particle file (design document, stage 17). A file such as the impact effects of a game
/// has dozens of systems, so the import is limited (<c>pcfSystemLimit</c>) and can be narrowed to names (<c>pcfNameFilter</c>).
/// Without a filter the effects are the root systems, the ones no other system has as a child. With a filter every system whose
/// name matches is an effect, also one that is a child of another, because naming a system is asking for it. Engine free.
/// </summary>
internal static class PcfSelection
{
    /// <summary>
    /// The path the content lookup (<c>ContentManager.ForImportedFile</c>) is started from. It only works from a path with a
    /// "materials" folder in it, and a .pcf is not in one: it lies in the game's "particles" folder, next to "materials". So the
    /// anchor is a made up file in the "materials" folder of that game folder. A file outside a "particles" folder counts its own
    /// folder as the game folder.
    /// </summary>
    public static string ContentAnchor(string pcfPath)
    {
        string path = (pcfPath ?? string.Empty).Replace('\\', '/');
        int index = path.LastIndexOf("/particles/", StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            index = path.LastIndexOf('/');
        }

        return (index < 0 ? "." : path[..index]) + "/materials/particle.vmt";
    }

    /// <summary>Selects the systems to import as particle effects, optionally narrowed by name and limited in count.</summary>
    /// <param name="filter">Names or parts of names, separated by commas or semicolons, compared without regard to case. Empty: all roots.</param>
    /// <param name="limit">The most effects imported; 0 or less is no limit.</param>
    public static PcfSelectionResult Select(PcfFile file, string filter, int limit)
    {
        string[] words = (filter ?? string.Empty)
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        IEnumerable<PcfSystem> candidates = words.Length == 0
            ? file.RootSystems()
            : file.Systems.Where(s => words.Any(w => (s.Name ?? string.Empty).Contains(w, StringComparison.OrdinalIgnoreCase)));

        List<PcfSystem> matching = candidates.ToList();
        List<PcfSystem> chosen = limit > 0 ? matching.Take(limit).ToList() : matching;
        return new PcfSelectionResult(chosen, matching.Count);
    }
}
