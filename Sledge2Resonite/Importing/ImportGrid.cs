using Elements.Core;
using FrooxEngine;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Places the slots of one batch import in a grid in front of the user (see <see cref="GridLayout"/>). The first slot
/// asks for the spot in front of the user, and that spot and the direction the user faces then stay the centre of the grid for
/// the whole batch, so the grid does not move or turn when the user looks around while a long import runs.
/// Textures, materials and LUTs all use the same grid. Must be used on the world thread.
/// </summary>
internal sealed class ImportGrid
{
    private readonly int count;
    private int placedCount;

    private bool originKnown;
    private float3 originPosition;
    private floatQ originRotation;
    private float userScale = 1f;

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

        // The distance grows with the size of the user, like the distance in front of them does.
        (float x, float y) = GridLayout.Offset(placedCount, count, ModSettings.TextureRows, ModSettings.ImportGridSpacing * userScale);
        slot.GlobalRotation = originRotation;
        slot.GlobalPosition = originPosition + originRotation * new float3(x, y, 0f);

        placedCount++;
    }
}
