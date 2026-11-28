using Sledge2Resonite.Valve;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Converter for the VertexLitGeneric shader (models). On top of the shared PBS specular conversion it
/// handles phong lighting, see <see cref="AlphaUsage.FromPhongRules"/> and <see cref="SpecularSettings.FromPhongRules"/>.
/// </summary>
internal class VertexLitGenericParser : PBSSpecularParser
{
    protected override AlphaUsage ResolveAlphaUsage(Vmt material) => AlphaUsage.FromPhongRules(material);

    protected override SpecularSettings ResolveSpecularSettings(Vmt material) => SpecularSettings.FromPhongRules(material);
}
