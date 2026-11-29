using System.Collections.Generic;

namespace Sledge2Resonite.Materials;

/// <summary>
/// The Source shader names the importer understands. Contains no engine types so it can be unit tested.
/// </summary>
internal static class ShaderNames
{
    public const string VertexLitGeneric = "vertexlitgeneric";
    public const string LightmappedGeneric = "lightmappedgeneric";
    public const string UnlitGeneric = "unlitgeneric";
    public const string Modulate = "modulate";
    public const string DecalModulate = "decalmodulate";
    public const string Refract = "refract";

    /// <summary>
    /// Shaders with their own conversion. Every other name is an alias or falls back.
    /// </summary>
    public static readonly string[] Primary =
    {
        VertexLitGeneric, LightmappedGeneric, UnlitGeneric, Modulate, DecalModulate, Refract,
    };

    /// <summary>
    /// Shaders that take the same parameters as a primary one (or are close enough), keyed by alias name.
    /// The SDK variants are the same shaders under another name. The blend and sprite shaders only differ in
    /// features the conversion cannot reproduce (vertex blending, billboarding), so they get the basic conversion.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>
    {
        ["sdk_vertexlitgeneric"] = VertexLitGeneric,

        ["sdk_lightmappedgeneric"] = LightmappedGeneric,
        ["worldvertextransition"] = LightmappedGeneric,
        ["lightmappedreflective"] = LightmappedGeneric,
        ["lightmapped_4wayblend"] = LightmappedGeneric,
        ["bms_lightmapped_4wayblend"] = LightmappedGeneric,

        ["sdk_unlitgeneric"] = UnlitGeneric,
        ["unlittwotexture"] = UnlitGeneric,
        ["sprite"] = UnlitGeneric,
        ["spritecard"] = UnlitGeneric,
    };
}
