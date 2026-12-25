using Sledge2Resonite.Materials;
using Sledge2Resonite.Valve;
using static Sledge2Resonite.Tests.TestRunner;
using System;
using System.Linq;

namespace Sledge2Resonite.Tests;

internal static class SkyHdrTests
{
    private const string ValveHdrFace = "\"sky\"\n{\n\t\"$hdrcompressedTexture\" \"skybox/sky_day01_01_hdrbk\"\t\n\t\"$nofog\" \"1\"\n\t\"$ignorez\" \"1\"\n" +
                                        "\t\"$basetexture\" \"skybox/sky_day01_01bk\"\n\t\"$basetexturetransform\" \"center 0 0 scale 1 2 rotate 0 translate 0 0\"\n}\n";

    private const string ValveHdrTop = "\"sky\"\n{\n\t\"$hdrcompressedTexture\" \"skybox/sky_day01_01_hdrup\"\t\n\t\"$nofog\" \"1\"\n\t\"$ignorez\" \"1\"\n" +
                                       "\t\"$basetexture\" \"skybox/sky_day01_01up\"\n\t//\"$basetexturetransform\" \"center 0 0 scale 1 2 rotate 0 translate 0 0\"\n}\n";

    private const string LdrFace = "\"unlitgeneric\"\n{\n\t\"$basetexture\" \"skybox/smokeskybk\"\n}\n";

    private const string SolidFace = "\"unlitgeneric\"\n{\n\t\"$color\" \"{ 0 0 0 }\"\n}\n";

    private static float[] Image(int width, int height, Func<int, int, float> value)
    {
        var pixels = new float[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = ((y * width) + x) * 4;
                pixels[i] = value(x, y);
                pixels[i + 1] = pixels[i];
                pixels[i + 2] = pixels[i];
                pixels[i + 3] = 1f;
            }
        }

        return pixels;
    }

    private static void AssertSamePicture(byte[] eightBitBgra, byte[] hdrBgra)
    {
        float[] eightBit = SkyPixels.FromSrgbBgra8ToLinear(eightBitBgra, SkyFaces.LdrSkyBrightness);
        float[] hdr = SkyPixels.DecodeCompressedHdr(hdrBgra);
        for (int channel = 0; channel < 3; channel++)
        {
            Assert.True(Math.Abs((eightBit[channel] / hdr[channel]) - 1f) < 0.03f, $"channel {channel}: 8 bit {eightBit[channel]} against HDR {hdr[channel]}");
        }
    }

    public static void Register()
    {
        TestRunner.Add("Sky HDR: a sky without HDR textures, or with an incomplete set, is built from the 8 bit ones", () =>
        {
            SkyFaceMaterial hdr = SkyFaceMaterial.FromVmt(Vmt.Parse(ValveHdrFace, "sky_day01_01_hdrbk"));
            SkyFaceMaterial ldr = SkyFaceMaterial.FromVmt(Vmt.Parse(LdrFace, "smokeskybk"));
            SkyFaceMaterial solid = SkyFaceMaterial.FromVmt(Vmt.Parse(SolidFace, "greenscreenbk"));

            Assert.True(SkyFaces.UsesHdr(new[] { hdr, hdr }, 2));
            Assert.True(SkyFaces.UsesHdr(new[] { hdr, solid }, 1));
            Assert.False(SkyFaces.UsesHdr(new[] { ldr, ldr }, 0));
            Assert.False(SkyFaces.UsesHdr(new[] { hdr, ldr }, 0));
            Assert.False(SkyFaces.UsesHdr(new[] { hdr, hdr }, 0));
            Assert.False(SkyFaces.UsesHdr(new[] { solid }, 0));
        });

        // --- the material of a face --------------------------------------------------------------
        TestRunner.Add("Sky face material: a Valve HDR face names both textures and the half height transform", () =>
        {
            SkyFaceMaterial face = SkyFaceMaterial.FromVmt(Vmt.Parse(ValveHdrFace, "sky_day01_01_hdrbk"));

            Assert.Equal("skybox/sky_day01_01_hdrbk", face.HdrTexture);
            Assert.Equal("skybox/sky_day01_01bk", face.LdrTexture);
            Assert.True(face.HasTexture);
            Assert.True(face.HasTransform);
            Assert.Equal(1f, face.Transform.ScaleX);
            Assert.Equal(2f, face.Transform.ScaleY);
            Assert.Equal(0f, face.Transform.OffsetY);
        });

        TestRunner.Add("Sky face material: a commented out transform means none", () =>
        {
            SkyFaceMaterial face = SkyFaceMaterial.FromVmt(Vmt.Parse(ValveHdrTop, "sky_day01_01_hdrup"));

            Assert.False(face.HasTransform);
            Assert.Equal("skybox/sky_day01_01_hdrup", face.HdrTexture);
        });

        TestRunner.Add("Sky face material: $hdrbasetexture wins over $hdrcompressedtexture, a plain sky has no HDR texture", () =>
        {
            SkyFaceMaterial both = SkyFaceMaterial.FromVmt(Vmt.Parse("\"sky\" { \"$hdrbasetexture\" \"a\" \"$hdrcompressedtexture\" \"b\" \"$basetexture\" \"c\" }", "x"));
            Assert.Equal("a", both.HdrTexture);

            SkyFaceMaterial plain = SkyFaceMaterial.FromVmt(Vmt.Parse("\"unlitgeneric\" { \"$basetexture\" \"c\" \"$color\" \"[1.2 1.2 1.2]\" }", "x"));
            Assert.Null(plain.HdrTexture);
            Assert.Equal("c", plain.LdrTexture);
            Assert.Floats([1.2f, 1.2f, 1.2f ], plain.Tint);
        });

        TestRunner.Add("Sky face material: the material reads its textures, so they are not reported as unread", () =>
        {
            Vmt vmt = Vmt.Parse(ValveHdrFace, "x");
            SkyFaceMaterial.FromVmt(vmt);

            Assert.False(vmt.UnreadKeys.Contains("$basetexture"));
            Assert.False(vmt.UnreadKeys.Contains("$hdrcompressedtexture"));
            Assert.False(vmt.UnreadKeys.Contains("$basetexturetransform"));
        });

        TestRunner.Add("Sky face material: a half height side texture without a transform is taken as the upper half of the face", () =>
        {
            SkyFaceMaterial plain = SkyFaceMaterial.FromVmt(Vmt.Parse("\"UnlitGeneric\" { \"$basetexture\" \"skybox/sky_day01_01bk\" \"$nofog\" 1 }", "x"));

            UvScaleOffset half = plain.TransformFor(512, 256, sideFace: true);
            Assert.Equal(1f, half.ScaleX);
            Assert.Equal(2f, half.ScaleY);

            Assert.True(plain.TransformFor(512, 512, sideFace: true).Equals(UvScaleOffset.Identity), "a square side is not changed");
            Assert.True(plain.TransformFor(512, 256, sideFace: false).Equals(UvScaleOffset.Identity), "top and bottom are not changed");
            Assert.True(plain.TransformFor(512, 128, sideFace: true).Equals(UvScaleOffset.Identity), "only exactly 2:1");
            Assert.True(plain.TransformFor(0, 0, sideFace: true).Equals(UvScaleOffset.Identity), "no size");
        });

        TestRunner.Add("Sky face material: a transform in the material wins over the half height rule", () =>
        {
            SkyFaceMaterial explicitScale = SkyFaceMaterial.FromVmt(Vmt.Parse(ValveHdrFace, "x"));
            Assert.Equal(2f, explicitScale.TransformFor(512, 256, true).ScaleY);

            SkyFaceMaterial other = SkyFaceMaterial.FromVmt(Vmt.Parse("\"sky\" { \"$basetexture\" \"a\" \"$basetexturetransform\" \"center 0 0 scale 2 2\" }", "x"));
            Assert.Equal(2f, other.TransformFor(512, 256, true).ScaleX);
            Assert.Equal(2f, other.TransformFor(512, 256, true).ScaleY);
        });

        TestRunner.Add("Sky face material: the edge a face needs counts the transform scale", () =>
        {
            SkyFaceMaterial half = SkyFaceMaterial.FromVmt(Vmt.Parse(ValveHdrFace, "x"));
            Assert.Equal(512, half.EffectiveEdge(512, 256, true));

            SkyFaceMaterial whole = SkyFaceMaterial.FromVmt(Vmt.Parse(ValveHdrTop, "x"));
            Assert.Equal(512, whole.EffectiveEdge(512, 512, false));
            Assert.Equal(1, whole.EffectiveEdge(0, 0, false));

            SkyFaceMaterial plain = SkyFaceMaterial.FromVmt(Vmt.Parse("\"UnlitGeneric\" { \"$basetexture\" \"a\" }", "x"));
            Assert.Equal(512, plain.EffectiveEdge(512, 256, true));
        });

        TestRunner.Add("Sky: the 8 bit boost is the measured factor of two and the side faces are the four around the horizon", () =>
        {
            Assert.Equal(2f, SkyFaces.LdrSkyBrightness);
            Assert.Equal(4, new[] { SkyFace.Front, SkyFace.Back, SkyFace.Left, SkyFace.Right, SkyFace.Up, SkyFace.Down }.Count(SkyFaces.IsSide));
            Assert.False(SkyFaces.IsSide(SkyFace.Up));
            Assert.False(SkyFaces.IsSide(SkyFace.Down));
        });

        // --- decoding ----------------------------------------------------------------------------
        TestRunner.Add("Sky HDR: compressed HDR is rgb times alpha times 16, an alpha of 16 is about a scale of one", () =>
        {
            // The floor texture of Valve's sky_day01_01: color (192, 233, 250) with an alpha of 16. Bytes are BGRA.
            float[] floor = SkyPixels.DecodeCompressedHdr([250, 233, 192, 16]);
            float scale = 16f / 255f * 16f;
            Assert.Floats([192f / 255f * scale, 233f / 255f * scale, 250f / 255f * scale, 1f], floor);
            Assert.True(Math.Abs(scale - 1f) < 0.01f, "a scale of about one");

            // The sun: a high alpha makes the color much brighter than 1.
            float[] sun = SkyPixels.DecodeCompressedHdr([255, 255, 255, 101]);
            Assert.True(sun[0] > 6f && sun[0] < 6.5f, "sun " + sun[0]);

            // No scale is black, the full scale is 16.
            Assert.Floats([0f, 0f, 0f, 1f], SkyPixels.DecodeCompressedHdr([255, 255, 255, 0]));
            Assert.Floats([16f, 16f, 16f, 1f], SkyPixels.DecodeCompressedHdr([255, 255, 255, 255]));
        });

        TestRunner.Add("Sky HDR: half floats are read as they are, bad texels do not poison the sky", () =>
        {
            byte[] raw = new byte[16];
            void Put(int index, float value) => BitConverter.GetBytes((Half)value).CopyTo(raw, index * 2);
            Put(0, 1f); Put(1, 6.5f); Put(2, 0.25f); Put(3, 1f);
            Put(4, float.NaN); Put(5, float.PositiveInfinity); Put(6, float.NegativeInfinity); Put(7, 1f);

            float[] decoded = SkyPixels.FromHalfRgba(raw, 2);

            Assert.Floats(new[] { 1f, 6.5f, 0.25f, 1f, 0f, 65504f, 0f, 1f }, decoded);
        });

        TestRunner.Add("Sky HDR: storing as half floats and reading back keeps the range", () =>
        {
            float[] image = { 0f, 0.5f, 6.3f, 1f, 16f, 100f, 0.001f, 1f };

            byte[] stored = SkyPixels.ToHalfRgba(image);
            float[] back = SkyPixels.FromHalfRgba(stored, 2);

            Assert.Equal(16, stored.Length);
            for (int i = 0; i < image.Length; i++)
            {
                Assert.True(Math.Abs(image[i] - back[i]) <= Math.Abs((image[i]) * 0.001f) + 1e-6f, $"{image[i]} became {back[i]}");
            }
        });

        TestRunner.Add("Sky pixels: 8 bit BGRA and floats convert both ways, and values are clamped on the way back", () =>
        {
            byte[] bgra = [10, 20, 30, 255, 0, 128, 255, 64];

            Assert.Equal(string.Join(",", bgra), string.Join(",", SkyPixels.ToBgra8(SkyPixels.FromBgra8(bgra))));
            // r = 3 and g = 5 clamp to 255, b = -1 and a = 0 give 0. The bytes come out as B, G, R, A.
            Assert.Equal("0,255,255,0", string.Join(",", SkyPixels.ToBgra8([3f, 5f, -1f, 0f])));
        });

        TestRunner.Add("Sky pixels: a solid color can be converted to linear", () =>
        {
            Assert.Floats(new[] { 1f, 0f, 0f, 1f }, SkyPixels.Solid([255, 0, 0], 1, true));
            float mid = SkyPixels.Solid([128, 128, 128], 1, true)[0];
            Assert.True(mid > 0.2f && mid < 0.22f, "mid grey in linear " + mid);
            Assert.Floats([128f / 255f, 128f / 255f, 128f / 255f, 1f], SkyPixels.Solid([128, 128, 128], 1, false));
        });

        TestRunner.Add("Sky pixels: a solid color can be given a gain after the conversion to linear", () =>
        {
            Assert.Floats(new[] { 2f, 0f, 0f, 1f }, SkyPixels.Solid(new byte[] { 255, 0, 0 }, 1, true, 2f));
            float plain = SkyPixels.Solid([128, 128, 128], 1, true)[0];
            Assert.Floats([plain * 2f, plain * 2f, plain * 2f, 1f], SkyPixels.Solid([128, 128, 128], 1, true, 2f));
            Assert.Floats([1f, 0f, 0f, 1f ], SkyPixels.Solid([255, 0, 0], 1, true, 1f));
        });

        TestRunner.Add("Sky pixels: 8 bit sRGB to linear takes BGRA to RGBA, applies the gain to color only and sets the alpha to one", () =>
        {
            // Bytes are B, G, R, A: pure red with some alpha, then a mid grey.
            float[] red = SkyPixels.FromSrgbBgra8ToLinear([0, 0, 255, 40 ], 1f);
            Assert.Floats([1f, 0f, 0f, 1f ], red);

            float[] boosted = SkyPixels.FromSrgbBgra8ToLinear([0, 0, 255, 40, 128, 128, 128, 255 ], SkyFaces.LdrSkyBrightness);
            float mid = SkyPixels.SrgbToLinear(128f / 255f) * 2f;
            Assert.Floats([2f, 0f, 0f, 1f, mid, mid, mid, 1f ], boosted);
        });

        TestRunner.Add("Sky pixels: an 8 bit face boosted by LdrSkyBrightness has the scale of the HDR face of the same picture", () =>
        {
            // Two real pixels of Valve's sky_day01_01 front face, the same place in sky_day01_01ft (8 bit, bytes B, G, R) and
            // sky_day01_01_hdrft (compressed HDR, bytes B, G, R, A): a cloud pixel at (60, 20) and a bright floor pixel at (100, 230).
            // Measured over the whole faces the HDR decode is twice the 8 bit one in linear light, these pixels agree to about 2 %.
            AssertSamePicture([147, 146, 143, 255 ], new byte[] { 241, 238, 227, 10 });
            AssertSamePicture([193, 213, 215, 255 ], new byte[] { 200, 248, 253, 22 });
        });

        // --- resampling --------------------------------------------------------------------------
        TestRunner.Add("Sky resample: the identity at the same size copies the image", () =>
        {
            float[] image = Image(4, 4, (x, y) => (x * 10) + y);

            Assert.Floats(image, SkyPixels.Resample(image, 4, 4, 4, UvScaleOffset.Identity));
        });

        TestRunner.Add("Sky resample: scale 1 2 puts the image in the upper half and repeats its last row below", () =>
        {
            // A 4 x 2 image (the half height texture of a 4 x 4 face): row 0 is 1, row 1 is 2.
            float[] image = Image(4, 2, (x, y) => y + 1);

            float[] face = SkyPixels.Resample(image, 4, 2, 4, new UvScaleOffset(1f, 2f, 0f, 0f));

            for (int x = 0; x < 4; x++)
            {
                Assert.Equal(1f, face[((0 * 4) + x) * 4], "row 0");
                Assert.Equal(2f, face[((1 * 4) + x) * 4], "row 1");
                Assert.Equal(2f, face[((2 * 4) + x) * 4], "row 2 repeats the last row");
                Assert.Equal(2f, face[((3 * 4) + x) * 4], "row 3 repeats the last row");
            }
        });

        TestRunner.Add("Sky resample: a smaller image is scaled up and keeps the range of an HDR value", () =>
        {
            float[] image = Image(2, 2, (x, y) => 8f);

            float[] face = SkyPixels.Resample(image, 2, 2, 8, UvScaleOffset.Identity);

            Assert.Equal(8 * 8 * 4, face.Length);
            Assert.True(face.Where((v, i) => i % 4 != 3).All(v => Math.Abs(v - 8f) < 1e-4f), "all 8");
        });

        // --- HDR brightness match ------------------------------------------------------------------
        TestRunner.Add("Sky HDR match: a sky that already matches its 8 bit version (HDR twice the 8 bit one) is left alone", () =>
        {
            Assert.Equal(1f, SkyFaces.HdrMatchGain(0.20, 0.40));
            Assert.Equal(1f, SkyFaces.HdrMatchGain(0.20, 0.41));
        });

        TestRunner.Add("Sky HDR match: the inboundsky numbers (HDR 0.09 against 8 bit 0.19) are brightened to about the 8 bit sky at twice", () =>
        {
            float gain = SkyFaces.HdrMatchGain(0.1912, 0.0903);
            Assert.True(Math.Abs((0.0903f * gain) - (0.1912f * SkyFaces.LdrSkyBrightness)) < 0.001f, $"gain {gain}");
        });

        TestRunner.Add("Sky HDR match: a brighter HDR sky is never dimmed, a broken mean or an extreme ratio is limited", () =>
        {
            Assert.Equal(1f, SkyFaces.HdrMatchGain(0.1, 2.0));
            Assert.Equal(1f, SkyFaces.HdrMatchGain(0.0, 0.5));
            Assert.Equal(1f, SkyFaces.HdrMatchGain(0.5, double.NaN));
            Assert.Equal(SkyFaces.MaxHdrMatchGain, SkyFaces.HdrMatchGain(0.5, 0.0001));
        });

        // --- turning -----------------------------------------------------------------------------
        TestRunner.Add("Sky rotate: a quarter turn clockwise moves the top left pixel to the top right", () =>
        {
            // a b / c d  becomes  c a / d b
            float[] image = Image(2, 2, (x, y) => 1 + x + (2 * y));

            float[] turned = SkyPixels.RotateQuarterTurns(image, 2, 1);

            Assert.Equal("3,1,4,2", string.Join(",", Enumerable.Range(0, 4).Select(p => (int)turned[p * 4])));
        });

        TestRunner.Add("Sky rotate: four turns are the identity, five are one, negative ones go the other way", () =>
        {
            float[] image = Image(3, 3, (x, y) => x + (3 * y));

            Assert.Floats(image, SkyPixels.RotateQuarterTurns(image, 3, 4));
            Assert.Floats(SkyPixels.RotateQuarterTurns(image, 3, 1), SkyPixels.RotateQuarterTurns(image, 3, 5));
            Assert.Floats(SkyPixels.RotateQuarterTurns(image, 3, 3), SkyPixels.RotateQuarterTurns(image, 3, -1));
            Assert.Floats(SkyPixels.RotateQuarterTurns(SkyPixels.RotateQuarterTurns(image, 3, 1), 3, 1), SkyPixels.RotateQuarterTurns(image, 3, 2));
        });
    }
}
