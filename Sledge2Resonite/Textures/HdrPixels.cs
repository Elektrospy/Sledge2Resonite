using Sledge2Resonite.Materials;
using System;
using System.Threading.Tasks;

namespace Sledge2Resonite.Textures;

/// <summary>The pixel layouts of the high dynamic range VTF formats.</summary>
internal enum HdrFormat
{
    /// <summary>RGBA16161616F: four half floats, 8 bytes a pixel.</summary>
    Half4,

    /// <summary>RGBA16161616: four 16 bit integers, 0 to 65535 is 0 to 1.</summary>
    UShort4,

    /// <summary>R32F: one float, shown as gray.</summary>
    Float1,

    /// <summary>RGB323232F: three floats.</summary>
    Float3,

    /// <summary>RGBA32323232F: four floats.</summary>
    Float4,

    /// <summary>Compressed HDR: BGRA8888 where the alpha is a shared exponent (see <see cref="SkyPixels.DecodeCompressedHdr"/>).</summary>
    CompressedBgra8,
}

/// <summary>What a VTF holds: one image, the six faces of a cubemap, or the slices of a volume.</summary>
internal enum VtfKind
{
    Flat,
    Cubemap,
    Volume,
}

/// <summary>
/// Reads the high dynamic range formats of VTF as linear RGBA floats, so their range survives (the VTF library
/// tone maps them to 8 bit, and does not read the 32 bit ones at all). Contains no engine or VTF types, so it can be unit tested.
/// </summary>
internal static class HdrPixels
{
    /// <summary>The biggest value a pixel keeps: the biggest finite half float.</summary>
    public const float MaxValue = 65504f;

    public static int BytesPerPixel(HdrFormat format) => format switch
    {
        HdrFormat.Half4 => 8,
        HdrFormat.UShort4 => 8,
        HdrFormat.Float1 => 4,
        HdrFormat.Float3 => 12,
        HdrFormat.Float4 => 16,
        _ => 4,
    };

    /// <summary>
    /// The pixels as RGBA floats. Bad values cannot poison the image: NaN, infinity and negative values become 0
    /// (positive infinity <see cref="MaxValue"/>). Float1 images are gray, formats without alpha get an alpha of 1.
    /// </summary>
    /// <exception cref="ArgumentException">There is less data than the image needs.</exception>
    public static float[] Decode(HdrFormat format, byte[] data, int width, int height)
    {
        int pixels = width * height;
        int needed = pixels * BytesPerPixel(format);
        if (data == null || data.Length < needed)
        {
            throw new ArgumentException($"A {width}x{height} {format} image needs {needed} bytes but has {data?.Length ?? 0}");
        }

        if (format == HdrFormat.CompressedBgra8)
        {
            return SkyPixels.DecodeCompressedHdr(data);
        }

        if (format == HdrFormat.Half4)
        {
            return Clean(SkyPixels.FromHalfRgba(data, pixels));
        }

        var result = new float[pixels * 4];
        Parallel.For(0, pixels, pixel =>
        {
            int source = pixel * BytesPerPixel(format);
            int target = pixel * 4;
            switch (format)
            {
                case HdrFormat.UShort4:
                    for (int c = 0; c < 4; c++)
                    {
                        result[target + c] = BitConverter.ToUInt16(data, source + c * 2) / 65535f;
                    }

                    break;
                case HdrFormat.Float1:
                    float gray = Sanitize(BitConverter.ToSingle(data, source));
                    result[target] = gray;
                    result[target + 1] = gray;
                    result[target + 2] = gray;
                    result[target + 3] = 1f;
                    break;
                case HdrFormat.Float3:
                    for (int c = 0; c < 3; c++)
                    {
                        result[target + c] = Sanitize(BitConverter.ToSingle(data, source + c * 4));
                    }

                    result[target + 3] = 1f;
                    break;
                default:
                    for (int c = 0; c < 4; c++)
                    {
                        result[target + c] = Sanitize(BitConverter.ToSingle(data, source + c * 4));
                    }

                    break;
            }
        });
        return result;
    }

    /// <summary>What a VTF with this many faces and slices is. Six faces (or seven, with the old sphere map) are a cubemap.</summary>
    public static VtfKind Classify(int faceCount, int sliceCount)
    {
        if (faceCount >= 6)
        {
            return VtfKind.Cubemap;
        }

        if (sliceCount > 1)
        {
            return VtfKind.Volume;
        }

        return VtfKind.Flat;
    }

    /// <summary>Source names the compressed HDR files "...hdr" (a sky "sky_day01_01hdr", a cubemap "c0_0_0.hdr").</summary>
    public static bool NameMarksHdr(string name) =>
        !string.IsNullOrEmpty(name) && name.EndsWith("hdr", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The index of a face in a cubemap VTF for each Source name: right, left, back, front, up, down. The cubemap faces
    /// are mapped to the engine like the sky faces (<see cref="SkyFaces.Layout"/>), but without the quarter turns the
    /// separate sky images of up and down need: they are cut from a cubemap with those faces turned.
    /// </summary>
    public static int VtfFaceIndex(SkyFace face) => face switch
    {
        SkyFace.Right => 0,
        SkyFace.Left => 1,
        SkyFace.Back => 2,
        SkyFace.Front => 3,
        SkyFace.Up => 4,
        _ => 5,
    };

    private static float[] Clean(float[] values)
    {
        Parallel.For(0, values.Length, i => values[i] = Sanitize(values[i]));
        return values;
    }

    private static float Sanitize(float value)
    {
        if (float.IsNaN(value) || value < 0f)
        {
            return 0f;
        }

        if (float.IsPositiveInfinity(value) || value > MaxValue)
        {
            return MaxValue;
        }

        return value;
    }
}
