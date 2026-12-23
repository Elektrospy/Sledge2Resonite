using System;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Receives the progress of one imported file. The engine implementation (<c>ImportProgress</c>) shows it in
/// Resonite's own import progress indicator, converters only need this interface.
/// </summary>
internal interface IImportProgress
{
    /// <summary>Reports how far the current file is, from 0 to 1, and what is being done.</summary>
    void Report(float fraction, string detail);
}

/// <summary>Ignores all progress, for callers that have no indicator.</summary>
internal sealed class NoImportProgress : IImportProgress
{
    public static NoImportProgress Instance { get; } = new();

    public void Report(float fraction, string detail)
    {
    }
}

/// <summary>A stretch of the progress bar that one phase of the import fills.</summary>
internal readonly record struct ProgressPhase(float Start, float End)
{
    /// <summary>Maps progress within the phase (0 to 1, clamped) to progress of the whole file.</summary>
    public float Map(float within) => Start + ((End - Start) * Math.Clamp(within, 0f, 1f));

    /// <summary>Progress of the whole file when <paramref name="done"/> of <paramref name="total"/> items of the phase are done.</summary>
    public float Step(int done, int total) => Map(total <= 0 ? 1f : (float)done / total);
}

/// <summary>
/// How the progress bar of one file is split into phases. Saving and converting textures takes by far the
/// longest, so it gets the biggest part.
/// </summary>
internal static class ImportPhases
{
    public static ProgressPhase Load { get; } = new(0f, 0.1f);
    public static ProgressPhase Textures { get; } = new(0.1f, 0.8f);
    public static ProgressPhase Maps { get; } = new(0.8f, 0.95f);
    public static ProgressPhase Finish { get; } = new(0.95f, 1f);
}

internal static class ImportProgressText
{
    /// <summary>The detail line: what is being done, and which file of a batch this is.</summary>
    public static string Describe(string detail, int fileIndex, int fileCount) =>
        fileCount > 1 ? $"{detail} ({fileIndex + 1}/{fileCount})" : detail ?? string.Empty;
}
