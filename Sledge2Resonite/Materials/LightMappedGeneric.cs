namespace Sledge2Resonite.Materials;

/// <summary>
/// Converter for the LightmappedGeneric shader (map geometry). Uses the shared PBS specular conversion with
/// the envmap rules only, as the shader has no phong lighting.
/// </summary>
internal class LightMappedGeneric : PbsSpecularParser
{
    // Uses the shared PBS specular conversion with the envmap rules only, as the shader has no phong lighting.
}
