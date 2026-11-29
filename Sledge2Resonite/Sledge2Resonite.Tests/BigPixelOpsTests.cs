using Sledge2Resonite.Textures;
using System;

namespace Sledge2Resonite.Tests;

/// <summary>
/// Arrays above 4 MB are processed in parallel chunks. These tests use arrays big enough for that and compare every byte
/// with the same operation on one pixel at a time, so a chunk border that splits a pixel would show.
/// </summary>
internal static class BigPixelOpsTests
{
    // 1.5 million pixels: above the parallel threshold and not a multiple of the chunk size
    private const int PixelCount = 1_500_001;

    private static byte[] Noise()
    {
        var data = new byte[PixelCount * 4];
        new Random(1234).NextBytes(data);
        return data;
    }

    private static byte[] Apply(byte[] source, Action<byte[]> operation)
    {
        byte[] copy = (byte[])source.Clone();
        operation(copy);
        return copy;
    }

    /// <summary>Runs the operation on every pixel alone (4 byte arrays, always sequential) as a reference.</summary>
    private static byte[] PerPixel(byte[] source, Action<byte[]> operation)
    {
        byte[] result = new byte[source.Length];
        for (int i = 0; i < source.Length; i += 4)
        {
            byte[] pixel = { source[i], source[i + 1], source[i + 2], source[i + 3] };
            operation(pixel);
            Buffer.BlockCopy(pixel, 0, result, i, 4);
        }

        return result;
    }

    private static void SameBytes(byte[] expected, byte[] actual, string what)
    {
        Assert.Equal(expected.Length, actual.Length, what + " length");
        for (int i = 0; i < expected.Length; i++)
        {
            if (expected[i] != actual[i])
            {
                throw new Exception($"{what}: byte {i} is {actual[i]}, expected {expected[i]}");
            }
        }
    }

    public static void Register()
    {
        TestRunner.Add("Big pixel ops: inverting green in parallel chunks equals doing it pixel by pixel", () =>
        {
            byte[] source = Noise();
            SameBytes(PerPixel(source, BgraPixelOps.InvertGreen), Apply(source, BgraPixelOps.InvertGreen), "invert green");
        });

        TestRunner.Add("Big pixel ops: sRGB to linear in parallel chunks equals doing it pixel by pixel", () =>
        {
            byte[] source = Noise();
            SameBytes(PerPixel(source, BgraPixelOps.ConvertSrgbToLinear), Apply(source, BgraPixelOps.ConvertSrgbToLinear), "srgb");
        });

        TestRunner.Add("Big pixel ops: blending over black in parallel chunks equals doing it pixel by pixel", () =>
        {
            byte[] source = Noise();
            SameBytes(PerPixel(source, BgraPixelOps.BlendOverBlack), Apply(source, BgraPixelOps.BlendOverBlack), "blend");
        });

        TestRunner.Add("Big pixel ops: SSBump conversion in parallel chunks equals doing it pixel by pixel", () =>
        {
            byte[] source = Noise();
            SameBytes(PerPixel(source, BgraPixelOps.ConvertSsBumpToNormal), Apply(source, BgraPixelOps.ConvertSsBumpToNormal), "ssbump");
        });
    }
}
