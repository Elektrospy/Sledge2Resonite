using Elements.Core;
using FrooxEngine;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Places imported slots in front of the user, laying consecutive imports out in a grid.
/// </summary>
internal sealed class ImportGrid
{
    private int placedCount;

    public void Place(Slot slot)
    {
        slot.PositionInFrontOfUser();

        if (placedCount != 0)
        {
            float3 offset = UniversalImporter.GridOffset(ref placedCount, ModSettings.TextureRows);
            slot.GlobalPosition += offset;
        }

        placedCount++;
    }
}
