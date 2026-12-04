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
    public const string Eyes = "eyes";
    public const string Water = "water";

    /// <summary>
    /// Shaders with their own conversion. Every other name is an alias or falls back.
    /// </summary>
    public static readonly string[] Primary =
    {
        VertexLitGeneric, LightmappedGeneric, UnlitGeneric, Modulate, DecalModulate, Refract, Eyes, Water,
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

        // Stage 11. The rope shaders are lit and have a "$bumpmap", which the unlit material cannot show (the rope looked
        // flat), so they use the lit conversion like SourceIO does (its cable is a lit Principled shader); the spline
        // geometry is mesh data. The "sky" shader is the HDR capable sky material; a complete set of six faces is
        // imported as one cubemap sky before it gets here.
        ["cable"] = VertexLitGeneric,
        ["splinerope"] = VertexLitGeneric,
        ["sky"] = UnlitGeneric,

        // Teeth are an ordinary lit material with an extra illumination factor.
        ["teeth"] = VertexLitGeneric,

        ["eyerefract"] = Eyes,
    };
}
