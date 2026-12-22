using Sledge2Resonite.Importing;
using Sledge2Resonite.Valve;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Converter for the eye shaders (Eyes, EyeRefract). Uses the vertex lit conversion with the iris as the albedo,
/// see <see cref="EyeMaterial"/>.
/// </summary>
internal sealed class EyesParser : VertexLitGenericParser
{
    protected override Task ConvertCoreAsync(Vmt material, string materialName, IImportProgress progress, IMaterialDestination destination)
    {
        if (EyeMaterial.UseIrisAsBaseTexture(material))
        {
            ModLog.Info($"Eyes: using the iris texture of {materialName} as the base texture");
        }

        if (EyeMaterial.UseCorneaAsNormalMap(material))
        {
            ModLog.Info($"Eyes: using the cornea texture of {materialName} as the normal map");
        }

        return base.ConvertCoreAsync(material, materialName, progress, destination);
    }
}
