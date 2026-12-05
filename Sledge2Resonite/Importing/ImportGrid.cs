using Elements.Core;
using FrooxEngine;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Places the slots of one batch import in a grid in front of the user (see <see cref="GridLayout"/>). The first slot
/// asks for the spot in front of the user, and that spot and the direction the user faces then stay the centre of the grid for
/// the whole batch, so the grid does not move or turn when the user looks around while a long import runs.
/// Textures, materials and LUTs all use the same grid. Must be used on the world thread.
/// </summary>
/// <remarks>
/// The size of an item is only known once it is built, and items are imported one after another. So a new item is placed
/// using the measured size of all items before it (the ones after it count as the minimum cell), and when the batch
/// is done <see cref="FinishAsync"/> measures everything and lays the whole grid out again, so a big item never overlaps
/// its neighbours.
/// </remarks>
internal sealed class ImportGrid
{
    /// <summary>Space between the edges of two neighbours, in meters for a user of normal size.</summary>
    private const float GapBetweenItems = 0.05f;

    private const string ProgressSlotName = "Import progress";

    /// <summary>How long <see cref="FinishAsync"/> waits for meshes that are still loading, so their size is known.</summary>
    private const int BoundsWaitMilliseconds = 1500;

    private readonly int count;
    private readonly List<Slot> slots = new();
    private readonly List<Measured> measured = new();

    private bool originKnown;
    private float3 originPosition;
    private floatQ originRotation;
    private float userScale = 1f;

    /// <summary>The extent of an item in the plane of the grid, and where its middle is relative to the slot.</summary>
    private readonly record struct Measured(bool Known, float Width, float Height, float CentreX, float CentreY);

    /// <param name="count">How many files the batch has, to centre the grid and to pick its shape.</param>
    public ImportGrid(int count)
    {
        this.count = count;
    }

    public void Place(Slot slot)
    {
        if (!originKnown)
        {
            slot.PositionInFrontOfUser();
            originPosition = slot.GlobalPosition;
            originRotation = slot.GlobalRotation;
            userScale = slot.LocalUserRoot?.GlobalScale ?? 1f;
            originKnown = true;
        }

        // The items before this one are finished, so their size is known now.
        for (int i = 0; i < slots.Count; i++)
        {
            if (!measured[i].Known)
            {
                measured[i] = Measure(slots[i]);
            }
        }

        slots.Add(slot);
        measured.Add(default);
        MoveToCell(slots.Count - 1, Pack());
    }

    /// <summary>
    /// Lays the whole grid out again with the real size of every item. Call it when the batch is done. Waits a moment
    /// for meshes that are still loading. A single item stays where it is. Never throws.
    /// </summary>
    public async Task FinishAsync()
    {
        try
        {
            if (slots.Count < 2)
            {
                return;
            }

            await default(ToWorld);
            DateTime giveUp = DateTime.UtcNow.AddMilliseconds(BoundsWaitMilliseconds);
            while (DateTime.UtcNow < giveUp && AnyBoundsPending())
            {
                await Task.Delay(100);
                await default(ToWorld);
            }

            for (int i = 0; i < slots.Count; i++)
            {
                measured[i] = Measure(slots[i]);
            }

            (float X, float Y)[] cells = Pack();
            for (int i = 0; i < slots.Count; i++)
            {
                MoveToCell(i, cells);
            }

            await default(ToBackground);
        }
        catch (Exception ex)
        {
            ModLog.Error($"Laying out the imported items failed: {ex.Message}");
        }
    }

    private (float X, float Y)[] Pack()
    {
        int items = Math.Max(count, slots.Count);
        var sizes = new GridLayout.ItemSize[items];
        for (int i = 0; i < slots.Count; i++)
        {
            if (measured[i].Known)
            {
                sizes[i] = new GridLayout.ItemSize(measured[i].Width, measured[i].Height);
            }
        }

        // The distances grow with the size of the user, like the distance in front of them does.
        return GridLayout.Pack(sizes, ModSettings.TextureRows, ModSettings.ImportGridSpacing * userScale, GapBetweenItems * userScale);
    }

    private void MoveToCell(int index, (float X, float Y)[] cells)
    {
        Slot slot = slots[index];
        if (slot == null || slot.IsRemoved)
        {
            return;
        }

        // The middle of the item, not its origin, goes to the middle of the cell.
        float x = cells[index].X - measured[index].CentreX;
        float y = cells[index].Y - measured[index].CentreY;
        slot.GlobalRotation = originRotation;
        slot.GlobalPosition = originPosition + originRotation * new float3(x, y, 0f);
    }

    private bool AnyBoundsPending()
    {
        foreach (Slot slot in slots)
        {
            if (slot != null && !slot.IsRemoved && !BoundsAvailable(slot))
            {
                return true;
            }
        }

        return false;
    }

    private static bool BoundsAvailable(Slot slot)
    {
        Slot progress = slot.FindChild(ProgressSlotName);
        bool wasActive = progress?.ActiveSelf ?? false;
        try
        {
            if (progress != null)
            {
                progress.ActiveSelf = false;
            }

            return slot.AreBoundingBoxesAvailable(false);
        }
        finally
        {
            if (progress != null)
            {
                progress.ActiveSelf = wasActive;
            }
        }
    }

    /// <summary>
    /// The extent of the slot and its children in the plane of the grid. The slot faces the way of the grid, so its own axes
    /// are the axes of the grid. The progress indicator is left out: it is bigger than most items and goes away.
    /// </summary>
    private Measured Measure(Slot slot)
    {
        if (slot == null || slot.IsRemoved)
        {
            return default;
        }

        Slot progress = slot.FindChild(ProgressSlotName);
        bool wasActive = progress?.ActiveSelf ?? false;
        try
        {
            if (progress != null)
            {
                progress.ActiveSelf = false;
            }

            if (!slot.AreBoundingBoxesAvailable(false))
            {
                return default;
            }

            BoundingBox box = slot.ComputeBoundingBox(false, slot, null, null);
            if (!box.IsValid)
            {
                return default;
            }

            float3 scale = slot.GlobalScale;
            float3 size = box.Size * scale;
            float3 centre = box.Center * scale;
            return new Measured(true, size.x, size.y, centre.x, centre.y);
        }
        catch (Exception ex)
        {
            ModLog.Debug($"Measuring {slot.Name} failed: {ex.Message}");
            return default;
        }
        finally
        {
            if (progress != null)
            {
                progress.ActiveSelf = wasActive;
            }
        }
    }
}
