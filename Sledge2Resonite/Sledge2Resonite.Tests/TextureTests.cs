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
            byte[] original = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
            byte[] pixels = (byte[])original.Clone();
            BgraPixelOps.InvertGreen(pixels);
            BgraPixelOps.InvertGreen(pixels);
            Assert.Equal(string.Join(",", original), string.Join(",", pixels));
        });

        TestRunner.Add("SSBump conversion: known pixel (bgra 255,0,0 -> normal) and alpha kept", () =>
        {
            // r=0, g=0, b=1: x = -0.4082, y = -0.7071, z = 0.5774 -> 75, 37, 201 after the 0..255 mapping
            byte[] pixels = { 255, 0, 0, 128 };
            BgraPixelOps.ConvertSsBumpToNormal(pixels);

            AssertNear(201, pixels[0], "blue (z)");
            AssertNear(37, pixels[1], "green (y)");
            AssertNear(75, pixels[2], "red (x)");
            Assert.Equal((byte)128, pixels[3], "alpha");
        });

        TestRunner.Add("SSBump conversion: white clamps z, x and y land on the middle", () =>
        {
            byte[] pixels = { 255, 255, 255, 255 };
            BgraPixelOps.ConvertSsBumpToNormal(pixels);

            AssertNear(255, pixels[0], "z");
            AssertNear(128, pixels[1], "y");
            AssertNear(128, pixels[2], "x");
        });

        TestRunner.Add("texture roles: color data vs data textures, normal maps", () =>
        {
            Assert.True(TextureRole.Albedo.IsColorData());
            Assert.True(TextureRole.Detail.IsColorData());
            Assert.True(TextureRole.Emission.IsColorData());
            Assert.False(TextureRole.Normal.IsColorData());
            Assert.False(TextureRole.Specular.IsColorData());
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

    private static void AssertNear(int expected, int actual, string what) =>
        Assert.True(Math.Abs(expected - actual) <= 1, $"{what}: expected ~{expected} but was {actual}");
}
