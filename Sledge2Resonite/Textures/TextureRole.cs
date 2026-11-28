namespace Sledge2Resonite.Textures;

/// <summary>
/// What a texture is used for. The role decides how it is decoded: its color profile
/// (color data is sRGB, everything else is linear data) and which processing it needs.
/// </summary>
internal enum TextureRole
{
    /// <summary>Base color ($basetexture), a standalone texture import.</summary>
    Albedo,

    /// <summary>Detail layer ($detail). A color layer, so sRGB.</summary>
    Detail,

    /// <summary>Tangent space normal map ($normalmap, $bumpmap).</summary>
    Normal,

    /// <summary>Self-shadowed bump map, converted to a normal map on import.</summary>
    SsBump,

    /// <summary>Specular or reflectivity data.</summary>
    Specular,

    /// <summary>
    /// An albedo that is reused as the color of a specular map. The map is sampled as linear data, so the
    /// sRGB encoded color channels are converted to linear and alpha (the specular mask) is kept as is.
    /// </summary>
    SpecularFromAlbedo,

    /// <summary>Self-illumination color. The alpha channel selects what glows, the rest is blended to black.</summary>
    Emission,

    /// <summary>Height or parallax data.</summary>
    Height,

    /// <summary>Any other data texture: masks, lookup tables, alpha donors.</summary>
    Mask,
}

internal static class TextureRoleExtensions
{
    /// <summary>Color textures are stored in sRGB, all data textures are linear.</summary>
    public static bool IsColorData(this TextureRole role) =>
        role is TextureRole.Albedo or TextureRole.Detail or TextureRole.Emission;

    public static bool IsNormalMap(this TextureRole role) =>
        role is TextureRole.Normal or TextureRole.SsBump;
}
