using System;
using System.Threading.Tasks;

namespace Sledge2Resonite.Textures;

/// <summary>
/// In-place conversions on BGRA32 pixel data (4 bytes per pixel: blue, green, red, alpha).
/// Done on the bytes before a bitmap is created, so the saved asset is already correct and
/// no second pass over a stored texture is needed.
/// </summary>
internal static class BgraPixelOps
{
    private const int BytesPerPixel = 4;

    // Atlases of animated textures are tens of millions of pixels, so big arrays are processed in parallel chunks.
    // A chunk is a multiple of the pixel size, so no pixel is ever split between two threads.
    private const int ParallelThresholdBytes = 1 << 22;
    private const int ChunkBytes = 1 << 20;

    private static readonly byte[] SrgbToLinearTable = BuildSrgbToLinearTable();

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
        ForEachChunk(bgra, (start, end) =>
        {
            for (int i = start + 1; i < end; i += BytesPerPixel)
            {
                bgra[i] = (byte)(255 - bgra[i]);
            }
        });
    }

    /// <summary>
    /// Converts a self-shadowed bump map (each channel holds the lighting from one of three basis
    /// directions) back into a tangent space normal map. Alpha is left alone.
    /// </summary>
    public static void ConvertSsBumpToNormal(byte[] bgra)
    {
        ForEachChunk(bgra, (start, end) =>
        {
            for (int i = start; i + 3 < end; i += BytesPerPixel)
            {
                float b = bgra[i] / 255f;
                float g = bgra[i + 1] / 255f;
                float r = bgra[i + 2] / 255f;

                // All three outputs are computed from the original pixel before anything is written.
                byte x = ToByte((r * BasisX0) + (g * BasisX1) + (b * BasisX2));
                byte y = ToByte((g * BasisY1) + (b * BasisY2));
                byte z = ToByte((r + g + b) * OneOverSqrt3);

                bgra[i + 2] = x;
                bgra[i + 1] = y;
                bgra[i] = z;
            }
        });
    }

    /// <summary>
    /// Converts the color channels from sRGB encoding to linear, for color data that ends up in a texture
    /// which is sampled as linear data (the RGB of a specular map built from an albedo). Alpha is data
    /// already and is left alone.
    /// </summary>
    public static void ConvertSrgbToLinear(byte[] bgra)
    {
        ForEachChunk(bgra, (start, end) =>
        {
            for (int i = start; i + 3 < end; i += BytesPerPixel)
            {
                bgra[i] = SrgbToLinearTable[bgra[i]];
                bgra[i + 1] = SrgbToLinearTable[bgra[i + 1]];
                bgra[i + 2] = SrgbToLinearTable[bgra[i + 2]];
            }
        });
    }

    /// <summary>
    /// Multiplies the color channels of BGRA pixels by a color (red, green and blue factors, 0 to 1 or above, clamped to the
    /// byte range), leaving alpha alone. For the setting that tints the specular map with "$color".
    /// </summary>
    public static void MultiplyColor(System.Span<byte> bgra, float red, float green, float blue)
    {
        for (int i = 0; i + 3 < bgra.Length; i += BytesPerPixel)
        {
            bgra[i] = ScaleByte(bgra[i], blue);
            bgra[i + 1] = ScaleByte(bgra[i + 1], green);
            bgra[i + 2] = ScaleByte(bgra[i + 2], red);
        }
    }

    private static byte ScaleByte(byte value, float factor) =>
        (byte)System.Math.Clamp((int)System.Math.Round(value * (float.IsFinite(factor) ? System.Math.Max(0f, factor) : 1f)), 0, 255);

    /// <summary>
    /// Blends every pixel over opaque black, so only the parts selected by the alpha channel remain:
    /// the color channels are multiplied by alpha and alpha becomes fully opaque. The multiplication is
    /// done on the stored values as they are, which is what the engine's pixel processing does as well.
    /// </summary>
    public static void BlendOverBlack(byte[] bgra)
    {
        ForEachChunk(bgra, (start, end) =>
        {
            for (int i = start; i + 3 < end; i += BytesPerPixel)
            {
                int alpha = bgra[i + 3];
                if (alpha != 255)
                {
                    bgra[i] = MultiplyByAlpha(bgra[i], alpha);
                    bgra[i + 1] = MultiplyByAlpha(bgra[i + 1], alpha);
                    bgra[i + 2] = MultiplyByAlpha(bgra[i + 2], alpha);
                    bgra[i + 3] = 255;
                }
            }
        });
    }

    /// <summary>
    /// Runs <paramref name="body"/> over the byte ranges <c>[start, end)</c> that cover the array: once for a small
    /// array, in parallel chunks for a big one. Every range starts at a pixel.
    /// </summary>
    private static void ForEachChunk(byte[] bgra, Action<int, int> body)
    {
        if (bgra.Length < ParallelThresholdBytes)
        {
            body(0, bgra.Length);
            return;
        }

        int chunks = (bgra.Length + ChunkBytes - 1) / ChunkBytes;
        Parallel.For(0, chunks, chunk =>
        {
            int start = chunk * ChunkBytes;
            body(start, Math.Min(bgra.Length, start + ChunkBytes));
        });
    }

    private static byte MultiplyByAlpha(byte channel, int alpha) => (byte)((channel * alpha + 127) / 255);

    private static byte[] BuildSrgbToLinearTable()
    {
        var table = new byte[256];
        for (int i = 0; i < table.Length; i++)
        {
            double encoded = i / 255.0;
            double linear = encoded <= 0.04045 ? encoded / 12.92 : Math.Pow((encoded + 0.055) / 1.055, 2.4);
            table[i] = (byte)Math.Round(linear * 255.0);
        }

        return table;
    }

    /// <summary>Maps a -1..1 vector component to 0..255.</summary>
    private static byte ToByte(float component)
    {
        float unit = Math.Clamp((component * 0.5f) + 0.5f, 0f, 1f);
        return (byte)MathF.Round(unit * 255f);
    }
}
