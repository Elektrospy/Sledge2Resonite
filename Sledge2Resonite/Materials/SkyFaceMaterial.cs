using Sledge2Resonite.Valve;
using System;
using System.Linq;

namespace Sledge2Resonite.Materials;

/// <summary>
/// What one face of a Source sky asks for in its material, resolved through the typed <see cref="Vmt"/> getters.
/// Contains no engine types so it can be unit tested. A sky material (shader "sky" or "unlitgeneric") names up to
/// two textures: the 8 bit one ("$basetexture") and an HDR one, either floating point ("$hdrbasetexture") or
/// compressed into 8 bits ("$hdrcompressedtexture", see <see cref="SkyPixels.DecodeCompressedHdr"/>).
/// </summary>
internal sealed record SkyFaceMaterial
{
    /// <summary>The HDR texture ("$hdrbasetexture", else "$hdrcompressedtexture"), null when there is none.</summary>
    public string HdrTexture { get; init; }

    /// <summary>The 8 bit texture ("$basetexture"), null when there is none.</summary>
    public string LdrTexture { get; init; }

    /// <summary>
    /// "$basetexturetransform" as a scale and offset on the texture coordinates of the image (V runs down, as the
    /// rows of the image do). Valve's skies use "scale 1 2" to store only the upper half of a face, the rest of the face is
    /// the last row of the image repeated (the texture is clamped).
    /// </summary>
    public UvScaleOffset Transform { get; init; } = UvScaleOffset.Identity;

    /// <summary>"$color" as a tint, values above 1 kept, see <see cref="SkyFaces.TextureTint"/>.</summary>
    public float[] Tint { get; init; } = { 1f, 1f, 1f };

    /// <summary>The color of the face when it has no texture at all, see <see cref="SkyFaces.SolidColor"/>.</summary>
    public byte[] SolidColor { get; init; } = { 255, 255, 255 };

    public bool HasTexture => HdrTexture != null || LdrTexture != null;

    public bool HasTransform => !Transform.Equals(UvScaleOffset.Identity);

    public static SkyFaceMaterial FromVmt(Vmt material)
    {
        // The hdr texture is read first and the base texture always, so neither is reported as unread.
        string hdr = material.GetString("$hdrbasetexture") ?? material.GetString("$hdrcompressedtexture");
        string ldr = material.GetString("$basetexture");

        TextureTransform transform = material.GetTransform("$basetexturetransform");
        UvScaleOffset uv = transform == null ? UvScaleOffset.Identity : StaticTransformSettings.Convert(transform, flipVertical: false);

        return new SkyFaceMaterial
        {
            HdrTexture = hdr,
            LdrTexture = ldr,
            Transform = uv,
            Tint = SkyFaces.TextureTint(material),
            SolidColor = SkyFaces.SolidColor(material),
        };
    }

    /// <summary>
    /// The transform to use for a texture of <paramref name="width"/> x <paramref name="height"/>: the one of the material
    /// when it has one. Without one, a side face whose texture is exactly twice as wide as high is taken to store only the
    /// upper half of the face, like Valve's HDR skies do with "scale 1 2" (a cube face is square, so stretching a 2:1 image over
    /// it would distort the sky, and Valve's own 8 bit sides of <c>sky_day01_01</c> are 512 x 256 with no transform in their
    /// material). Everything else gets the identity.
    /// </summary>
    public UvScaleOffset TransformFor(int width, int height, bool sideFace)
    {
        if (HasTransform)
        {
            return Transform;
        }

        return sideFace && height > 0 && width == 2 * height ? new UvScaleOffset(1f, 2f, 0f, 0f) : UvScaleOffset.Identity;
    }

    /// <summary>
    /// The edge (in pixels) a face needs to show a texture of <paramref name="width"/> x <paramref name="height"/> without
    /// losing detail, with <see cref="TransformFor"/>: a texture stored at half height is 512 x 256 and fills a 512 x 512
    /// face. At least 1.
    /// </summary>
    public int EffectiveEdge(int width, int height, bool sideFace)
    {
        UvScaleOffset transform = TransformFor(width, height, sideFace);
        double edge = Math.Max(width * Math.Abs(transform.ScaleX), height * Math.Abs(transform.ScaleY));
        return (int)Math.Max(1, Math.Round(edge));
    }
}
