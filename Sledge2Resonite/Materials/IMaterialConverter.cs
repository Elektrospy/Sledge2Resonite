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
    /// </summary>
    Task ConvertAsync(Vmt material, string materialName);
}
