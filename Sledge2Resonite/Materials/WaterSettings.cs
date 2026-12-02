using Sledge2Resonite.Valve;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Everything the water conversion reads from a <c>Water</c> VMT, through the typed <see cref="Vmt"/> getters so
/// that <see cref="Vmt.UnreadKeys"/> stays truthful. Source water is a refracting, reflecting surface that fades to
/// the fog color with depth; Resonite has no such shader, so the conversion is a transparent PBS metallic material
/// that carries the look: the normal map (the ripples), the fog color as tint and a high smoothness (see
/// <c>WaterParser</c> for why <c>RefractMaterial</c> and <c>FresnelMaterial</c> were not used). Contains no engine
/// types so it can be unit tested.
/// </summary>
internal sealed record WaterSettings
{
    /// <summary>The smoothness of the surface: still water is a mirror, the ripples come from the normal map.</summary>
    public const float Smoothness = 0.9f;

    /// <summary>The alpha of the tint. Water is see through, but the tint has to stay visible.</summary>
    public const float TintAlpha = 0.6f;

    /// <summary>"$normalmap", otherwise "$bumpmap". Null when the water has none (a flat tinted surface then).</summary>
    public string NormalMap { get; init; }

    /// <summary>"$basetexture", the texture of cheap water that has no reflection or refraction. Null when there is none.</summary>
    public string BaseTexture { get; init; }

    /// <summary>
    /// The tint as RGB in the 0-1 range: "$fogcolor" (the color of deep water), otherwise "$refracttint", otherwise
    /// "$color". Null when the material has none, the surface is then white.
    /// </summary>
    public float[] Tint { get; init; }

    /// <summary>The material is fully see through at the tint (<see cref="TintAlpha"/>) and opaque with a base texture only.</summary>
    public float Alpha => BaseTexture != null && NormalMap == null ? 1f : TintAlpha;

    public static WaterSettings FromVmt(Vmt material) => new()
    {
        NormalMap = material.GetString("$normalmap") ?? material.GetString("$bumpmap"),
        BaseTexture = material.GetString("$basetexture"),
        Tint = material.GetUnitVector("$fogcolor", 3)
            ?? material.GetUnitVector("$refracttint", 3)
            ?? material.GetUnitVector("$color", 3),
    };
}
