using Sledge2Resonite.Materials;
using Sledge2Resonite.Valve;
using static Sledge2Resonite.Tests.TestRunner;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Tests;

internal static class SkyTests
{
    private const string SkyDay0101 = "sky_day01_01";
    private const string Skybox = "skybox";
    private const string AVtfName = "a.vtf";
    private const string BVmtName = "b.vmt";
    private const string BaseTextureKey = "$basetexture";
    private const string Vertexlitgeneric = "vertexlitgeneric";

    private static readonly string[] Suffixes = { "bk", "dn", "ft", "lf", "rt", "up" };

    private static string[] FullSky(string folder, string name) =>
        Suffixes.Select(suffix => $"{folder}/{name}{suffix}.vmt").ToArray();

    private static int SrgbByte(float linear) => (int)System.Math.Round(SkyPixels.LinearToSrgb(linear) * 255f);

    public static void Register()
    {
        // --- names -------------------------------------------------------------------------------
        TestRunner.Add("Sky: the six suffixes name the six faces, in any case", () =>
        {
            var expected = new Dictionary<string, SkyFace>
            {
                ["rt"] = SkyFace.Right, ["lf"] = SkyFace.Left, ["up"] = SkyFace.Up,
                ["dn"] = SkyFace.Down, ["ft"] = SkyFace.Front, ["bk"] = SkyFace.Back,
            };

            foreach (KeyValuePair<string, SkyFace> pair in expected)
            {
                Assert.True(SkyFaces.TryParseName(SkyDay0101 + pair.Key, out string name, out SkyFace face), pair.Key);
                Assert.Equal(SkyDay0101, name);
                Assert.Equal(pair.Value, face);
                Assert.True(SkyFaces.TryParseName("SKY_DAY01_01" + pair.Key.ToUpperInvariant(), out _, out SkyFace upper), pair.Key);
                Assert.Equal(pair.Value, upper);
            }
        });

        TestRunner.Add("Sky: names without a face suffix or without a sky name do not parse", () =>
        {
            Assert.False(SkyFaces.TryParseName(SkyDay0101, out _, out _));
            Assert.False(SkyFaces.TryParseName("bk", out _, out _));
            Assert.False(SkyFaces.TryParseName("", out _, out _));
            Assert.False(SkyFaces.TryParseName(null, out _, out _));
        });

        // --- sets --------------------------------------------------------------------------------
        TestRunner.Add("Sky: six files of one sky and folder are one set", () =>
        {
            IReadOnlyList<SkySet> sets = SkyFaces.FindSets(FullSky(Skybox, SkyDay0101), out var used);

            Assert.Equal(1, sets.Count);
            Assert.Equal(SkyDay0101, sets[0].Name);
            Assert.Equal(6, sets[0].Faces.Count);
            Assert.Equal(6, used.Count);
            Assert.Equal("skybox/sky_day01_01ft.vmt", sets[0].Faces[SkyFace.Front]);
        });

        TestRunner.Add("Sky: five files are not a sky and stay single files", () =>
        {
            string[] files = FullSky(Skybox, SkyDay0101).Take(5).ToArray();

            Assert.Equal(0, SkyFaces.FindSets(files, out var used).Count);
            Assert.Equal(0, used.Count);
        });

        TestRunner.Add("Sky: the same name in two folders is two skies, and mixed drops are separated", () =>
        {
            string[] files = FullSky("a", "sky").Concat(FullSky("b", "sky")).Concat(["a/wall.vmt", "a/skyft.vtf"]).ToArray();

            IReadOnlyList<SkySet> sets = SkyFaces.FindSets(files, out var used);

            Assert.Equal(2, sets.Count);
            Assert.Equal(12, used.Count);
            Assert.False(used.Contains("a/wall.vmt"));
        });

        TestRunner.Add("Sky: only material files form a set, folders and extensions are compared ignoring case", () =>
        {
            string[] textures = Suffixes.Select(s => "skybox/sky" + s + ".vtf").ToArray();
            Assert.Equal(0, SkyFaces.FindSets(textures, out _).Count);

            string[] mixedCase = Suffixes.Select(s => "Skybox/Sky" + s.ToUpperInvariant() + ".VMT").ToArray();
            Assert.Equal(1, SkyFaces.FindSets(mixedCase, out _).Count);
        });

        TestRunner.Add("Sky: the same face twice keeps the first file", () =>
        {
            string[] files = FullSky("s", "x").Concat(["s/xbk.VMT"]).ToArray();

            IReadOnlyList<SkySet> sets = SkyFaces.FindSets(files, out _);

            Assert.Equal(1, sets.Count);
            Assert.Equal("s/xbk.vmt", sets[0].Faces[SkyFace.Back]);
        });

        TestRunner.Add("Sky: a name ending in hdr is an HDR sky", () =>
        {
            Assert.True(SkyFaces.FindSets(FullSky("s", "sky_day01_01_hdr"), out _)[0].IsHdr);
            Assert.False(SkyFaces.FindSets(FullSky("s", SkyDay0101), out _)[0].IsHdr);
        });

        // --- plan --------------------------------------------------------------------------------
        TestRunner.Add("Sky plan: a sky is one item where its first file was dropped, other files keep their order", () =>
        {
            string[] sky = FullSky(Skybox, "s");
            var files = new List<string> { AVtfName, sky[2], BVmtName, sky[0], sky[1], sky[3], sky[4], sky[5], "c.raw" };

            IReadOnlyList<BatchItem> plan = SkyFaces.Plan(files);

            Assert.Equal(4, plan.Count);
            Assert.Equal(AVtfName, plan[0].Path);
            Assert.Equal("s", plan[1].Sky.Name);
            Assert.Null(plan[1].Path);
            Assert.Equal(BVmtName, plan[2].Path);
            Assert.Equal("c.raw", plan[3].Path);
        });

        TestRunner.Add("Sky plan: with no sky every file is an item", () =>
        {
            IReadOnlyList<BatchItem> plan = SkyFaces.Plan(new[] { AVtfName, BVmtName });

            Assert.Equal(2, plan.Count);
            Assert.True(plan.All(item => item.Sky == null));
            Assert.Equal(BVmtName, plan[1].DisplayName);
        });

        TestRunner.Add("Sky plan: the display name of a sky names it", () =>
        {
            Assert.Equal("sky s", SkyFaces.Plan(FullSky("d", "s"))[0].DisplayName);
        });

        // --- layout ------------------------------------------------------------------------------
        TestRunner.Add("Sky layout: every Source face and every cube face is used exactly once", () =>
        {
            IReadOnlyList<SkyFaceSlot> layout = SkyFaces.Layout(1, 3);

            Assert.Equal(6, layout.Select(slot => slot.Source).Distinct().Count());
            Assert.Equal(6, layout.Select(slot => slot.Cube).Distinct().Count());
        });

        TestRunner.Add("Sky layout: sides map to the horizontal axes, up and down to Y, and only up and down turn", () =>
        {
            Dictionary<SkyFace, SkyFaceSlot> layout = SkyFaces.Layout(1, 3).ToDictionary(slot => slot.Source);

            Assert.Equal(CubeFace.PosZ, layout[SkyFace.Front].Cube);
            Assert.Equal(CubeFace.NegZ, layout[SkyFace.Back].Cube);
            Assert.Equal(CubeFace.NegX, layout[SkyFace.Right].Cube);
            Assert.Equal(CubeFace.PosX, layout[SkyFace.Left].Cube);
            Assert.Equal(CubeFace.PosY, layout[SkyFace.Up].Cube);
            Assert.Equal(CubeFace.NegY, layout[SkyFace.Down].Cube);

            foreach (SkyFace side in new[] { SkyFace.Front, SkyFace.Back, SkyFace.Right, SkyFace.Left })
            {
                Assert.Equal(0, layout[side].QuarterTurns, side.ToString());
            }

            Assert.Equal(1, layout[SkyFace.Up].QuarterTurns);
            Assert.Equal(3, layout[SkyFace.Down].QuarterTurns);
        });

        TestRunner.Add("Sky layout: turns are taken modulo 4, negative ones included", () =>
        {
            Dictionary<SkyFace, SkyFaceSlot> layout = SkyFaces.Layout(-1, 6).ToDictionary(slot => slot.Source);

            Assert.Equal(3, layout[SkyFace.Up].QuarterTurns);
            Assert.Equal(2, layout[SkyFace.Down].QuarterTurns);
        });

        TestRunner.Add("Sky layout: the defaults turn the top and bottom against each other", () =>
        {
            Assert.Equal(4, SkyFaces.DefaultUpQuarterTurns + SkyFaces.DefaultDownQuarterTurns);
        });

        // --- cube size ---------------------------------------------------------------------------
        TestRunner.Add("Sky cube size: the biggest edge rounded up to a power of two, capped", () =>
        {
            Assert.Equal(1024, SkyFaces.CubeSize([1024, 512, 1024]));
            Assert.Equal(1024, SkyFaces.CubeSize([600, 1000]));
            Assert.Equal(512, SkyFaces.CubeSize([257]));
            Assert.Equal(4096, SkyFaces.CubeSize([8192]));
            Assert.Equal(2048, SkyFaces.CubeSize([8192], 2048));
            Assert.Equal(1, SkyFaces.CubeSize([]));
            Assert.Equal(16, SkyFaces.CubeSize([], 4096, SkyFaces.SolidCubeSize));
        });

        TestRunner.Add("Sky: a face without a texture is drawn in its $color, white without one", () =>
        {
            Vmt black = Vmt.Parse("\"unlitgeneric\" { \"$nofog\" 1 \"$ignorez\" 1 \"$color\" \"{ 0 0 0 }\" }", "greenscreenrt");
            Assert.Equal("0, 0, 0", string.Join(", ", SkyFaces.SolidColor(black)));

            Vmt grey = Vmt.Parse("\"unlitgeneric\" { \"$color\" \"[0.5 1 0]\" }", "x");
            Assert.Equal("128, 255, 0", string.Join(", ", SkyFaces.SolidColor(grey)));

            Assert.Equal("255, 255, 255", string.Join(", ", SkyFaces.SolidColor(Vmt.Parse("\"unlitgeneric\" { }", "x"))));
        });

        TestRunner.Add("Sky tint: $color above 1 is kept, negatives are not, white without one", () =>
        {
            Vmt bright = Vmt.Parse("\"sky\" { \"$color\" \"[ 1.2 1.2 1.2 ]\" }", "x");
            Assert.Floats([1.2f, 1.2f, 1.2f], SkyFaces.TextureTint(bright));
            Assert.Floats([1f, 1f, 1f ], SkyFaces.TextureTint(Vmt.Parse("\"sky\" { }", "x")));
            Assert.Floats([0f, 0.5f, 1f ], SkyFaces.TextureTint(Vmt.Parse("\"sky\" { \"$color\" \"[ -1 0.5 1 ]\" }", "x")));
        });

        TestRunner.Add("Sky tint: the first tint is the sky tint, and disagreeing faces are reported", () =>
        {
            float[] a = [1.2f, 1.2f, 1.2f];
            float[] b = [1f, 1f, 1f ];

            Assert.Floats(a, SkyFaces.CommonTint([a, (float[])a.Clone()], out bool same));
            Assert.False(same);
            Assert.Floats(a, SkyFaces.CommonTint([a, b], out bool differs));
            Assert.True(differs);
            Assert.Floats(b, SkyFaces.CommonTint([], out bool none));
            Assert.False(none);
        });

        TestRunner.Add("Sky brightness: multiplies the tint, and a broken setting changes nothing", () =>
        {
            float[] tint = [1.2f, 1f, 0.5f];

            Assert.Floats([2.4f, 2f, 1f ], SkyFaces.ApplyBrightness(tint, 2f));
            Assert.Floats(tint, SkyFaces.ApplyBrightness(tint, 1f));
            foreach (float broken in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Floats(tint, SkyFaces.ApplyBrightness(tint, broken), broken.ToString());
            }
        });

        // --- eyes and the other new shaders ------------------------------------------------------
        TestRunner.Add("Eyes: the iris becomes the base texture when there is none", () =>
        {
            Vmt vmt = Vmt.Parse("\"Eyes\" { \"$iris\" \"models/eyes/iris_blue\" \"$corneatexture\" \"models/eyes/cornea\" }", "eye");

            Assert.True(EyeMaterial.UseIrisAsBaseTexture(vmt));
            Assert.Equal("models/eyes/iris_blue", vmt.GetString(BaseTextureKey));
            Assert.False(vmt.UnreadKeys.Contains("$iris"), "the iris counts as read");
            Assert.True(vmt.UnreadKeys.Contains("$corneatexture"), "the cornea is still unread");
        });

        TestRunner.Add("Eyes: an existing base texture wins and a missing iris changes nothing", () =>
        {
            Vmt withBase = Vmt.Parse("\"Eyes\" { \"$iris\" \"a\" \"$basetexture\" \"b\" }", "eye");
            Assert.False(EyeMaterial.UseIrisAsBaseTexture(withBase));
            Assert.Equal("b", withBase.GetString(BaseTextureKey));

            Vmt bare = Vmt.Parse("\"Eyes\" { }", "eye");
            Assert.False(EyeMaterial.UseIrisAsBaseTexture(bare));
            Assert.Null(bare.GetString(BaseTextureKey));
        });

        TestRunner.Add("Sky pixels: linear floats become 8 bit sRGB bytes and back", () =>
        {
            byte[] bytes = SkyPixels.ToSrgbBgra8([1f, 0f, 0.5f, 1f, 2f, -1f, 0f, 0f ]);
            // pixel 1: r 1, g 0, b 0.5 -> BGRA bytes; pixel 2: values outside 0..1 are clamped
            Assert.Equal((byte)SrgbByte(0.5f), bytes[0]);
            Assert.Equal((byte)0, bytes[1]);
            Assert.Equal((byte)255, bytes[2]);
            Assert.Equal((byte)255, bytes[3]);
            Assert.Equal((byte)0, bytes[4]);
            Assert.Equal((byte)0, bytes[5]);
            Assert.Equal((byte)255, bytes[6]);
            Assert.Equal((byte)0, bytes[7]);

            // sRGB 128 is about 0.2158 linear, and back again
            float linear = SkyPixels.SrgbToLinear(128f / 255f);
            Assert.Equal((byte)128, SkyPixels.ToSrgbBgra8(new[] { linear, linear, linear, 1f })[0]);
        });

        TestRunner.Add("Sky pixels: Describe gives the mean and the biggest color value", () =>
        {
            (float mean, float max) = SkyPixels.Describe([0f, 0f, 0f, 1f, 1f, 2f, 3f, 1f ]);
            Assert.Equal(1f, mean);
            Assert.Equal(3f, max);
            Assert.Equal(0f, SkyPixels.Describe([]).Mean);
        });

        TestRunner.Add("Specular tint: the color channels are multiplied, alpha is kept", () =>
        {
            // BGRA bytes of one pixel: blue 100, green 200, red 50, alpha 77
            byte[] pixel = [100, 200, 50, 77];
            Sledge2Resonite.Textures.BgraPixelOps.MultiplyColor(pixel, 0.5f, 1f, 2f);
            Assert.Equal((byte)200, pixel[0]);
            Assert.Equal((byte)200, pixel[1]);
            Assert.Equal((byte)25, pixel[2]);
            Assert.Equal((byte)77, pixel[3]);
        });

        TestRunner.Add("Eyes: the cornea texture becomes the normal map when there is none", () =>
        {
            Vmt eyes = Vmt.Parse("\"EyeRefract\" { \"$iris\" \"a\" \"$corneatexture\" \"c\" }", "eye");
            Assert.True(EyeMaterial.UseCorneaAsNormalMap(eyes));
            Assert.Equal("c", eyes.GetString("$normalmap"));

            Vmt withNormal = Vmt.Parse("\"EyeRefract\" { \"$corneatexture\" \"c\" \"$bumpmap\" \"n\" }", "eye");
            Assert.False(EyeMaterial.UseCorneaAsNormalMap(withNormal));
            Assert.Null(withNormal.GetString("$normalmap"));

            Assert.False(EyeMaterial.UseCorneaAsNormalMap(Vmt.Parse("\"Eyes\" { }", "eye")));
        });

        TestRunner.Add("Shader names: eyes, teeth, cable, splinerope and sky have a conversion", () =>
        {
            Assert.True(ShaderNames.Primary.Contains("eyes"));
            Assert.Equal("eyes", ShaderNames.Aliases["eyerefract"]);
            Assert.Equal(Vertexlitgeneric, ShaderNames.Aliases["teeth"]);
            Assert.Equal(Vertexlitgeneric, ShaderNames.Aliases["cable"]);
            Assert.Equal(Vertexlitgeneric, ShaderNames.Aliases["splinerope"]);
            Assert.Equal("unlitgeneric", ShaderNames.Aliases["sky"]);
        });
    }
}
