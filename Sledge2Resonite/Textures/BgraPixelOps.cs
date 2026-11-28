using System;

namespace Sledge2Resonite.Textures;

/// <summary>
/// In-place conversions on BGRA32 pixel data (4 bytes per pixel: blue, green, red, alpha).
/// Done on the bytes before a bitmap is created, so the saved asset is already correct and
/// no second pass over a stored texture is needed.
/// </summary>
internal static class BgraPixelOps
{
    private const int BytesPerPixel = 4;

    // Rows of the transposed Source engine bump basis, used by SSBump conversion.
    private const float OneOverSqrt3 = 0.57735025882720947f;
    private const float BasisX0 = 0.81649661064147949f;
    private const float BasisX1 = -0.40824833512306213f;
    private const float BasisX2 = -0.40824833512306213f;
    private const float BasisY1 = 0.70710676908493042f;
    private const float BasisY2 = -0.7071068286895752f;

    /// <summary>
    /// Source stores normal maps with the DirectX convention (green points down), Resonite uses
    /// OpenGL (green points up), so the green channel is inverted. Alpha is left alone.
    /// </summary>
    public static void InvertGreen(byte[] bgra)
    {
        for (int i = 1; i < bgra.Length; i += BytesPerPixel)
        {
            bgra[i] = (byte)(255 - bgra[i]);
        }
    }

    /// <summary>
    /// Converts a self-shadowed bump map (each channel holds the lighting from one of three basis
    /// directions) back into a tangent space normal map. Alpha is left alone.
    /// </summary>
    public static void ConvertSsBumpToNormal(byte[] bgra)
    {
        for (int i = 0; i + 3 < bgra.Length; i += BytesPerPixel)
        {
            float b = bgra[i] / 255f;
            float g = bgra[i + 1] / 255f;
            float r = bgra[i + 2] / 255f;

            // All three outputs are computed from the original pixel before anything is written.
            byte x = ToByte(r * BasisX0 + g * BasisX1 + b * BasisX2);
            byte y = ToByte(g * BasisY1 + b * BasisY2);
            byte z = ToByte((r + g + b) * OneOverSqrt3);

            bgra[i + 2] = x;
            bgra[i + 1] = y;
            bgra[i] = z;
        }
    }

    /// <summary>Maps a -1..1 vector component to 0..255.</summary>
    private static byte ToByte(float component)
    {
        float unit = Math.Clamp(component * 0.5f + 0.5f, 0f, 1f);
        return (byte)MathF.Round(unit * 255f);
    }
}
