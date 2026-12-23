using System;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Pixel work for skies on floating point RGBA images (four floats per pixel, rows from the top), without engine types
/// so it can be unit tested. Floats are used so the HDR range survives: a sky is resampled, turned and only then
/// stored (as half floats for an HDR sky, as bytes for an 8 bit one).
/// </summary>
internal static class SkyPixels
{
    /// <summary>
    /// The range of the compressed HDR encoding: the alpha channel (0 to 255) is a scale of 0 to this value.
    /// </summary>
    public const float CompressedHdrRange = 16f;

    /// <summary>
    /// Decodes the 8 bit "compressed HDR" texture of a sky (BGRA bytes) to linear floating point RGBA: the color
    /// channels are the color divided by its scale, the alpha channel is that scale, so
    /// <c>color = rgb * alpha * 16</c> (all in 0 to 1 first). An alpha of 16 (about 6 %) is a scale of one. The result has an
    /// alpha of 1. The colors are taken as linear, they carry no gamma curve. This follows Valve's format as seen in its skies
    /// (a bright sun region has a high alpha, a floor texture a constant of 16), it is not tested against the Source
    /// shader.
    /// </summary>
    public static float[] DecodeCompressedHdr(byte[] bgra)
    {
        var result = new float[bgra.Length];
        Parallel.For(0, bgra.Length / 4, pixel =>
        {
            int i = pixel * 4;
            float scale = bgra[i + 3] / 255f * CompressedHdrRange;
            result[i + 0] = bgra[i + 2] / 255f * scale;
            result[i + 1] = bgra[i + 1] / 255f * scale;
            result[i + 2] = bgra[i + 0] / 255f * scale;
            result[i + 3] = 1f;
        });
        return result;
    }

    /// <summary>
    /// Reads the half float RGBA data of an HDR VTF ("$hdrbasetexture", format RGBA16161616F, 8 bytes a pixel) as linear
    /// floats. NaN and infinity become 0 and 65504, since a bad texel must not poison the sky.
    /// </summary>
    public static float[] FromHalfRgba(byte[] raw, int pixelCount)
    {
        var result = new float[pixelCount * 4];
        Parallel.For(0, pixelCount * 4, i =>
        {
            float value = (float)BitConverter.ToHalf(raw, i * 2);
            if (float.IsNaN(value))
                result[i] = 0f;
            else if (float.IsPositiveInfinity(value))
                result[i] = 65504f;
            else if (float.IsNegativeInfinity(value))
                result[i] = 0f;
            else
                result[i] = value;
        });
        return result;
    }

    /// <summary>8 bit BGRA as RGBA floats in 0 to 1, without any color conversion.</summary>
    public static float[] FromBgra8(byte[] bgra)
    {
        var result = new float[bgra.Length];
        Parallel.For(0, bgra.Length / 4, pixel =>
        {
            int i = pixel * 4;
            result[i + 0] = bgra[i + 2] / 255f;
            result[i + 1] = bgra[i + 1] / 255f;
            result[i + 2] = bgra[i + 0] / 255f;
            result[i + 3] = bgra[i + 3] / 255f;
        });
        return result;
    }

    private static readonly float[] SrgbByteToLinear = BuildSrgbTable();

    private static float[] BuildSrgbTable()
    {
        var table = new float[256];
        for (int i = 0; i < 256; i++)
        {
            table[i] = SrgbToLinear(i / 255f);
        }

        return table;
    }

    /// <summary>
    /// 8 bit sRGB BGRA as linear RGBA floats, the color channels multiplied by <paramref name="gain"/>. The alpha channel
    /// becomes 1: a sky has no use for it. This is how an 8 bit sky is brought to the scale of an HDR sky (see
    /// <see cref="SkyFaces.LdrSkyBrightness"/>), in the pixels, since a material tint above 1 was not reliable in the viewer.
    /// </summary>
    public static float[] FromSrgbBgra8ToLinear(byte[] bgra, float gain)
    {
        var result = new float[bgra.Length];
        Parallel.For(0, bgra.Length / 4, pixel =>
        {
            int i = pixel * 4;
            result[i + 0] = SrgbByteToLinear[bgra[i + 2]] * gain;
            result[i + 1] = SrgbByteToLinear[bgra[i + 1]] * gain;
            result[i + 2] = SrgbByteToLinear[bgra[i + 0]] * gain;
            result[i + 3] = 1f;
        });
        return result;
    }

    /// <summary>RGBA floats back to 8 bit BGRA, clamped to 0 to 1.</summary>
    public static byte[] ToBgra8(float[] rgba)
    {
        var result = new byte[rgba.Length];
        Parallel.For(0, rgba.Length / 4, pixel =>
        {
            int i = pixel * 4;
            result[i + 0] = ToByte(rgba[i + 2]);
            result[i + 1] = ToByte(rgba[i + 1]);
            result[i + 2] = ToByte(rgba[i + 0]);
            result[i + 3] = ToByte(rgba[i + 3]);
        });
        return result;
    }

    /// <summary>RGBA floats as half floats (little endian, 8 bytes a pixel), the HDR format the cubemap is stored in.</summary>
    public static byte[] ToHalfRgba(float[] rgba)
    {
        var result = new byte[rgba.Length * 2];
        Parallel.For(0, rgba.Length, i =>
        {
            ushort bits = BitConverter.HalfToUInt16Bits((Half)Math.Clamp(rgba[i], -65504f, 65504f));
            result[i * 2] = (byte)bits;
            result[(i * 2) + 1] = (byte)(bits >> 8);
        });
        return result;
    }

    /// <summary>
    /// An image of one color, for a face without a texture. <paramref name="linear"/> converts the sRGB bytes to linear first,
    /// <paramref name="gain"/> multiplies the color afterwards (1 leaves it as it is).
    /// </summary>
    public static float[] Solid(byte[] rgb, int size, bool linear, float gain = 1f)
    {
        var result = new float[size * size * 4];
        float r = rgb[0] / 255f, g = rgb[1] / 255f, b = rgb[2] / 255f;
        if (linear)
        {
            r = SrgbToLinear(r);
            g = SrgbToLinear(g);
            b = SrgbToLinear(b);
        }

        r *= gain;
        g *= gain;
        b *= gain;

        for (int i = 0; i < result.Length; i += 4)
        {
            result[i] = r;
            result[i + 1] = g;
            result[i + 2] = b;
            result[i + 3] = 1f;
        }

        return result;
    }

    public static float SrgbToLinear(float value) =>
        value <= 0.04045f ? value / 12.92f : (float)Math.Pow((value + 0.055f) / 1.055f, 2.4f);

    public static float LinearToSrgb(float value) =>
        value <= 0.0031308f ? value * 12.92f : (1.055f * (float)Math.Pow(value, 1f / 2.4f)) - 0.055f;

    /// <summary>
    /// Linear RGBA floats as 8 bit sRGB BGRA (the color channels go through the sRGB curve, clamped to 0 to 1, the alpha
    /// channel is kept as is). This is the form of a cubemap that the engine's own cubemap creator makes from 8 bit pictures:
    /// an 8 bit sky is stored this way (setting <c>skyLdrAs8Bit</c>) instead of as half floats.
    /// </summary>
    public static byte[] ToSrgbBgra8(float[] linearRgba)
    {
        var result = new byte[linearRgba.Length];
        Parallel.For(0, linearRgba.Length / 4, pixel =>
        {
            int i = pixel * 4;
            result[i + 0] = ToByte(LinearToSrgb(Math.Clamp(linearRgba[i + 2], 0f, 1f)));
            result[i + 1] = ToByte(LinearToSrgb(Math.Clamp(linearRgba[i + 1], 0f, 1f)));
            result[i + 2] = ToByte(LinearToSrgb(Math.Clamp(linearRgba[i + 0], 0f, 1f)));
            result[i + 3] = ToByte(linearRgba[i + 3]);
        });
        return result;
    }

    /// <summary>The sum of the red, green and blue values (alpha left out) and the number of those values, to combine faces into one mean.</summary>
    public static (double Sum, long Count) SumRgb(float[] rgba)
    {
        double sum = 0;
        long count = 0;
        for (int i = 0; i + 3 < rgba.Length; i += 4)
        {
            sum += rgba[i] + rgba[i + 1] + rgba[i + 2];
            count += 3;
        }

        return (sum, count);
    }

    /// <summary>
    /// The mean and the biggest value of the color channels of an image (RGBA floats), for a log line that says how bright a
    /// face came out. Meant to find out why a sky looks too dark without a debugger: a mean near 0 means the source
    /// texture is dark, a normal mean with a dark result in game means the engine side is at fault.
    /// </summary>
    public static (float Mean, float Max) Describe(float[] rgba)
    {
        double sum = 0;
        float max = 0f;
        long count = 0;
        for (int i = 0; i + 3 < rgba.Length; i += 4)
        {
            for (int c = 0; c < 3; c++)
            {
                float value = rgba[i + c];
                sum += value;
                if (value > max)
                {
                    max = value;
                }
            }

            count += 3;
        }

        return (count == 0 ? 0f : (float)(sum / count), max);
    }

    /// <summary>
    /// Resamples an image into a square face of <paramref name="size"/> pixels. Every pixel of the face looks up the
    /// source at <c>uv * scale + offset</c> (the transform of the material, see <see cref="SkyFaceMaterial.Transform"/>),
    /// with bilinear filtering and the coordinates clamped to the image, so the edge rows repeat outwards like a clamped
    /// texture does. With the identity transform this is a plain scale of the image to the face.
    /// </summary>
    public static float[] Resample(float[] source, int sourceWidth, int sourceHeight, int size, UvScaleOffset transform)
    {
        var result = new float[size * size * 4];
        Parallel.For(0, size, y =>
        {
            float v = (Math.Clamp((transform.ScaleY * ((y + 0.5f) / size)) + transform.OffsetY, 0f, 1f) * sourceHeight) - 0.5f;
            int y0 = (int)Math.Floor(v);
            float fy = v - y0;
            int row0 = Math.Clamp(y0, 0, sourceHeight - 1);
            int row1 = Math.Clamp(y0 + 1, 0, sourceHeight - 1);

            for (int x = 0; x < size; x++)
            {
                float u = (Math.Clamp((transform.ScaleX * ((x + 0.5f) / size)) + transform.OffsetX, 0f, 1f) * sourceWidth) - 0.5f;
                int x0 = (int)Math.Floor(u);
                float fx = u - x0;
                int col0 = Math.Clamp(x0, 0, sourceWidth - 1);
                int col1 = Math.Clamp(x0 + 1, 0, sourceWidth - 1);

                int destination = ((y * size) + x) * 4;
                for (int c = 0; c < 4; c++)
                {
                    float top = (source[(((row0 * sourceWidth) + col0) * 4) + c] * (1 - fx)) + (source[(((row0 * sourceWidth) + col1) * 4) + c] * fx);
                    float bottom = (source[(((row1 * sourceWidth) + col0) * 4) + c] * (1 - fx)) + (source[(((row1 * sourceWidth) + col1) * 4) + c] * fx);
                    result[destination + c] = (top * (1 - fy)) + (bottom * fy);
                }
            }
        });
        return result;
    }

    /// <summary>Turns a square image clockwise by quarter turns (any integer, taken modulo 4).</summary>
    public static float[] RotateQuarterTurns(float[] image, int size, int quarterTurns)
    {
        int turns = ((quarterTurns % 4) + 4) % 4;
        float[] current = image;
        for (int turn = 0; turn < turns; turn++)
        {
            var next = new float[current.Length];
            float[] from = current;
            Parallel.For(0, size, yd =>
            {
                for (int xd = 0; xd < size; xd++)
                {
                    // Clockwise: the pixel at (x, y) goes to (size - 1 - y, x).
                    int xs = yd;
                    int ys = size - 1 - xd;
                    Array.Copy(from, ((ys * size) + xs) * 4, next, ((yd * size) + xd) * 4, 4);
                }
            });
            current = next;
        }

        return current;
    }

    private static byte ToByte(float value) => (byte)Math.Round(Math.Clamp(value, 0f, 1f) * 255f);
}
