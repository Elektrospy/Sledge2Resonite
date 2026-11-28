namespace Sledge2Resonite.Materials;

/// <summary>
/// Converter for the VertexLitGeneric shader (models). Currently uses the shared PBS specular conversion as is.
/// </summary>
/// <remarks>
/// TODO: "$phong" and its mask parameters belong here, by overriding <see cref="PBSSpecularParser.ResolveAlphaUsage"/>.
/// </remarks>
internal class VertexLitGenericParser : PBSSpecularParser
{
}
