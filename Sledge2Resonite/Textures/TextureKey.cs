namespace Sledge2Resonite.Textures;

/// <summary>
/// Identifies one converted texture: the same VTF decodes differently per role
/// (albedo is sRGB, a normal map is flipped), so the role is part of the key.
/// </summary>
internal readonly record struct TextureKey(string Name, TextureRole Role, bool GenerateMipmaps)
{
    /// <summary>Names are case-insensitive, like Source paths.</summary>
    public static TextureKey Create(string name, TextureRole role, bool generateMipmaps = false) =>
        new(name.ToLowerInvariant(), role, generateMipmaps);
}
