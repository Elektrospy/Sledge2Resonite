using Elements.Core;
using FrooxEngine;
using Sledge2Resonite.Utilities;
using System;
using System.Threading.Tasks;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Shows the progress of one imported file in Resonite's own import progress indicator, the same one the native
/// importers use (<see cref="EntityHelper.SpawnProgressIndicator"/>). Like the native importers it lives on a slot of its
/// own that is not saved, here a child of the imported object, so it appears where the object will be and is never saved
/// with it. The indicator does not remove itself when it is done, so that slot is destroyed a moment after the import
/// finished (a little longer after a failure, so the message can be read). Reports made before the indicator exists are
/// kept and shown once it does. Every failure to show progress is logged and ignored, an import never fails because
/// of its indicator.
/// </summary>
internal sealed class ImportProgress : IImportProgress
{
    /// <summary>How long a finished indicator stays, so the user sees that the import is done.</summary>
    private const float DoneVisibleSeconds = 2f;

    /// <summary>How long a failed indicator stays, long enough to read the reason.</summary>
    internal const float FailedVisibleSeconds = 8f;

    private readonly string title;
    private readonly int fileIndex;
    private readonly int fileCount;
    private readonly ImportGrid grid;
    private readonly object gate = new();

    private IProgressIndicator indicator;
    private Slot indicatorSlot;
    private float lastFraction;
    private string lastDetail = string.Empty;
    private bool finished;
    private bool failed;
    private string finalMessage;

    /// <param name="grid">The grid of the batch, which also places the slot of this file (see <see cref="ImportProgressExtensions.PlaceSlot"/>).</param>
    public ImportProgress(string fileName, int fileIndex, int fileCount, ImportGrid grid)
    {
        this.grid = grid;
        title = $"Importing {fileName}";
        this.fileIndex = fileIndex;
        this.fileCount = fileCount;
    }

    /// <summary>Puts <paramref name="slot"/> into the next cell of the batch grid. World thread only.</summary>
    public void Place(Slot slot) => grid.Place(slot);

    /// <summary>Spawns the indicator on <paramref name="slot"/>. Ends on the world thread.</summary>
    public async Task AttachAsync(Slot slot)
    {
        if (indicator != null || slot == null)
        {
            return;
        }

        await default(ToWorld);
        try
        {
            // The slot is not persistent, so the indicator is not saved with the object it sits on.
            Slot holder = slot.AddSlot("Import progress");
            holder.PersistentSelf = false;

            IProgressIndicator spawned = await EntityHelper.SpawnProgressIndicator(holder);
            bool alreadyFinished;
            bool alreadyFailed;
            string message;
            lock (gate)
            {
                indicator = spawned;
                alreadyFinished = finished;
                alreadyFailed = failed;
                message = finalMessage;

                // After a finish the slot is handed to the removal right here, otherwise Done or Fail will do it.
                indicatorSlot = alreadyFinished ? null : holder;
            }

            Push();
            if (alreadyFinished)
            {
                // The import ended while the indicator was being spawned: show how it ended, then remove it.
                Guard(() =>
                {
                    if (alreadyFailed)
                    {
                        spawned.ProgressFail(message);
                    }
                    else
                    {
                        spawned.ProgressDone(message);
                    }
                });
                ScheduleRemoval(holder, alreadyFailed ? FailedVisibleSeconds : DoneVisibleSeconds);
            }
        }
        catch (Exception ex)
        {
            ModLog.Info($"The import progress indicator could not be spawned: {ex.Message}");
        }
    }

    public void Report(float fraction, string detail)
    {
        lock (gate)
        {
            if (finished)
            {
                return;
            }

            lastFraction = Math.Clamp(fraction, 0f, 1f);
            lastDetail = ImportProgressText.Describe(detail, fileIndex, fileCount);
        }

        Push();
    }

    public void Done(string message)
    {
        lock (gate)
        {
            finished = true;
            finalMessage = message;
        }

        Guard(() => indicator?.ProgressDone(message));
        ScheduleRemoval(DoneVisibleSeconds);
    }

    public void Fail(string message)
    {
        lock (gate)
        {
            finished = true;
            failed = true;
            finalMessage = message;
        }

        Guard(() => indicator?.ProgressFail(message));
        ScheduleRemoval(FailedVisibleSeconds);
    }

    private void ScheduleRemoval(float seconds)
    {
        Slot holder;
        lock (gate)
        {
            holder = indicatorSlot;
            indicatorSlot = null;
        }

        if (holder != null)
        {
            ScheduleRemoval(holder, seconds);
        }
    }

    /// <summary>Destroys the slot of the indicator after <paramref name="seconds"/>. Can be called from any thread.</summary>
    private static void ScheduleRemoval(Slot holder, float seconds)
    {
        Guard(() =>
        {
            World world = holder.World;
            world.RunSynchronously(() => world.RunInSeconds(seconds, () =>
            {
                if (!holder.IsRemoved)
                {
                    holder.Destroy();
                }
            }));
        });
    }

    private void Push()
    {
        float fraction;
        string detail;
        lock (gate)
        {
            fraction = lastFraction;
            detail = lastDetail;
        }

        // The indicator hands the change over to the world thread itself, so this can run on any thread.
        Guard(() => indicator?.UpdateProgress(fraction, title, detail));
    }

    private static void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ModLog.Debug($"Updating the import progress failed: {ex.Message}");
        }
    }
}

internal static class ImportProgressExtensions
{
    /// <summary>
    /// Positions the slot of an imported material in the grid of its batch, or in front of the user when there is no
    /// batch (a converter used on its own). World thread only.
    /// </summary>
    public static void PlaceSlot(this IImportProgress progress, Slot slot)
    {
        if (progress is ImportProgress native)
        {
            native.Place(slot);
        }
        else
        {
            slot.PositionInFrontOfUser();
        }
    }

    /// <summary>Attaches the native progress indicator to <paramref name="slot"/>, if this is an engine progress.</summary>
    public static Task AttachAsync(this IImportProgress progress, Slot slot) =>
        progress is ImportProgress native ? native.AttachAsync(slot) : Task.CompletedTask;
}
