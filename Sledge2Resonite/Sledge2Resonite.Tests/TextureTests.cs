using Sledge2Resonite.Textures;
using System;

namespace Sledge2Resonite.Tests;

internal static class TextureTests
{
    public static void Register()
    {
        TestRunner.Add("InvertGreen flips only the green channel", () =>
        {
            byte[] pixels = { 10, 20, 30, 40, 0, 255, 0, 255 };
            BgraPixelOps.InvertGreen(pixels);
            Assert.Equal("10,235,30,40,0,0,0,255", string.Join(",", pixels));
        });

        TestRunner.Add("InvertGreen twice restores the original and ignores a trailing partial pixel", () =>
        {
            byte[] original = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
            byte[] pixels = (byte[])original.Clone();
            BgraPixelOps.InvertGreen(pixels);
            BgraPixelOps.InvertGreen(pixels);
            Assert.Equal(string.Join(",", original), string.Join(",", pixels));
        });

        TestRunner.Add("SSBump conversion: known pixel (bgra 255,0,0 -> normal) and alpha kept", () =>
        {
            // r=0, g=0, b=1: x = -0.4082, y = -0.7071, z = 0.5774 -> 75, 37, 201 after the 0..255 mapping
            byte[] pixels = [255, 0, 0, 128];
            BgraPixelOps.ConvertSsBumpToNormal(pixels);

            AssertNear(201, pixels[0], "blue (z)");
            AssertNear(37, pixels[1], "green (y)");
            AssertNear(75, pixels[2], "red (x)");
            Assert.Equal((byte)128, pixels[3], "alpha");
        });

        TestRunner.Add("SSBump conversion: white clamps z, x and y land on the middle", () =>
        {
            byte[] pixels =[255, 255, 255, 255];
            BgraPixelOps.ConvertSsBumpToNormal(pixels);

            AssertNear(255, pixels[0], "z");
            AssertNear(128, pixels[1], "y");
            AssertNear(128, pixels[2], "x");
        });

        TestRunner.Add("sRGB to linear: known values, endpoints fixed, alpha and trailing partial pixel untouched", () =>
        {
            // 188 is about 50% in sRGB encoding and 128 is about 21.6% (55/255) of it in linear light.
            byte[] pixels = { 0, 128, 188, 77, 255, 255, 255, 0, 9, 9, 9 };
            BgraPixelOps.ConvertSrgbToLinear(pixels);

            Assert.Equal("0,55,128,77,255,255,255,0,9,9,9", string.Join(",", pixels));
        });

        TestRunner.Add("sRGB to linear: the dark end uses the linear segment and the table never decreases", () =>
        {
            byte[] ramp = new byte[256 * 4];
            for (int i = 0; i < 256; i++)
            {
                ramp[i * 4] = (byte)i;
                ramp[(i * 4) + 1] = (byte)i;
                ramp[(i * 4) + 2] = (byte)i;
            }

            BgraPixelOps.ConvertSrgbToLinear(ramp);
            Assert.Equal((byte)0, ramp[5 * 4], "5 is on the linear segment and rounds to 0");
            Assert.Equal((byte)1, ramp[10 * 4], "10 is on the linear segment and rounds to 1");
            Assert.Equal((byte)2, ramp[20 * 4], "20 is on the power curve");
            for (int i = 1; i < 256; i++)
            {
                Assert.True(ramp[i * 4] >= ramp[(i - 1) * 4], $"monotonic at {i}");
            }
        });

        TestRunner.Add("blend over black: matches alpha * color, becomes opaque, opaque pixels untouched", () =>
        {
            // 200,128,64 at alpha 128 -> 100,64,32 (what the old engine blend produced), then alpha 0 and 255
            byte[] pixels = { 200, 128, 64, 128, 90, 80, 70, 0, 10, 20, 30, 255, 5 };
            BgraPixelOps.BlendOverBlack(pixels);

            Assert.Equal("100,64,32,255,0,0,0,255,10,20,30,255,5", string.Join(",", pixels));
        });

        TestRunner.Add("texture roles: color data vs data textures, normal maps", () =>
        {
            Assert.True(TextureRole.Albedo.IsColorData());
            Assert.True(TextureRole.Detail.IsColorData());
            Assert.True(TextureRole.Emission.IsColorData());
            Assert.False(TextureRole.Normal.IsColorData());
            Assert.False(TextureRole.Specular.IsColorData());
            Assert.False(TextureRole.SpecularFromAlbedo.IsColorData(), "stored linear, converted by the pixel op");
            Assert.False(TextureRole.Height.IsColorData());
            Assert.False(TextureRole.Mask.IsColorData());

            Assert.True(TextureRole.Normal.IsNormalMap());
            Assert.True(TextureRole.SsBump.IsNormalMap());
            Assert.False(TextureRole.Albedo.IsNormalMap());
        });

        TestRunner.Add("texture key: case-insensitive name, role and mipmaps distinguish entries", () =>
        {
            Assert.Equal(TextureKey.Create("Models/Lamp", TextureRole.Albedo), TextureKey.Create("models/lamp", TextureRole.Albedo));
            Assert.False(TextureKey.Create("lamp", TextureRole.Albedo).Equals(TextureKey.Create("lamp", TextureRole.Normal)));
            Assert.False(TextureKey.Create("lamp", TextureRole.Specular).Equals(TextureKey.Create("lamp", TextureRole.Specular, true)));
        });
    }

    public static void RegisterLut()
    {
        TestRunner.Add("LUT layout: a 32x32x32 RGB file is accepted, any other size is not", () =>
        {
            Assert.Equal(98304, Sledge2Resonite.Importing.LutLayout.ExpectedByteCount);
            Assert.True(Sledge2Resonite.Importing.LutLayout.IsValidLength(98304));
            Assert.False(Sledge2Resonite.Importing.LutLayout.IsValidLength(98303));
            Assert.False(Sledge2Resonite.Importing.LutLayout.IsValidLength(32768), "pixel count is not the byte count");
            Assert.False(Sledge2Resonite.Importing.LutLayout.IsValidLength(0));
        });
    }

    private static void AssertNear(int expected, int actual, string what) =>
        Assert.True(Math.Abs(expected - actual) <= 1, $"{what}: expected ~{expected} but was {actual}");
}
