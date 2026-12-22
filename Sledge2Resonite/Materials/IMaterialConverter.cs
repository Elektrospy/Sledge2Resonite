using Sledge2Resonite.Importing;
using Sledge2Resonite.Valve;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Turns a parsed Source material into its Resonite equivalent. One converter handles one shader
/// (or a group of shaders with the same parameter set), see <see cref="MaterialConverterRegistry"/>.
/// </summary>
internal interface IMaterialConverter
{
    /// <summary>
    /// Creates the Resonite material for <paramref name="material"/> in the focused world.
    /// Called from a background thread, implementations switch to the world thread themselves.
    /// <paramref name="progress"/> receives how far the conversion is. Implementations that spawn a slot also attach
    /// the progress indicator to it (see <c>ImportProgressExtensions.AttachAsync</c>).
    /// Without a <paramref name="destination"/> the material gets a slot of its own in the world, with a material orb.
    /// With one, it is put on that slot and no orb is created.
    /// </summary>
    Task ConvertAsync(Vmt material, string materialName, IImportProgress progress, IMaterialDestination destination = null);
}

/// <summary>
/// Where a converter puts a material that must not show up as an orb of its own. The interface is empty to keep this file
/// free of engine types, <see cref="MaterialSlot"/> is the implementation.
/// </summary>
internal interface IMaterialDestination
{
}
