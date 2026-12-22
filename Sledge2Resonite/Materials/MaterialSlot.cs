using FrooxEngine;
using Sledge2Resonite.Importing;

namespace Sledge2Resonite.Materials;

/// <summary>
/// An existing slot that receives the material of a conversion, without a material orb. Used for materials that only
/// belong to something else, such as the materials of a particle system.
/// </summary>
internal sealed class MaterialSlot : IMaterialDestination
{
    public MaterialSlot(Slot slot)
    {
        Slot = slot;
    }

    public Slot Slot { get; }

    /// <summary>
    /// The slot a converter builds its material on: the one of <paramref name="destination"/>, or else a new slot
    /// "Material: name" in the focused world, placed in the batch grid. Must be called on the world thread.
    /// </summary>
    public static Slot Open(string materialName, IImportProgress progress, IMaterialDestination destination)
    {
        if (destination is MaterialSlot given)
        {
            return given.Slot;
        }

        Slot slot = Engine.Current.WorldManager.FocusedWorld.AddSlot("Material: " + materialName);
        progress.PlaceSlot(slot);
        return slot;
    }
}
