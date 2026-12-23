using Sledge2Resonite.Textures;
using Sledge2Resonite.Valve;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Tests;

internal static class AnimationProxyTests
{
    private const string BaseTextureKey = "$basetexture";

    // animatedflare_1.vmt as shipped, with Windows line endings, commented-out parameters and an unquoted value.
    private static readonly string AnimatedFlare = string.Join("\r\n", new[]
    {
        "\"UnlitGeneric\"",
        "{",
        "\t\"$basetexture\" \"effects/lensFlare/animatedflare_1\"",
        "//    \"$translucent\" \"1\"",
        "//    \"$vertexcolor\" \"1\"",
        "//   \"$vertexalpha\" \"1\"",
        "//    \"$ignorez\"     \"1\"",
        "    \"$additive\" 1",
        "",
        "    \"Proxies\" ",
        "    { ",
        "        \"MaterialModifyAnimated\" ",
        "        { ",
        "            \"animatedTextureVar\" \"$basetexture\" ",
        "            \"animatedTextureFrameNumVar\" \"$frame\" ",
        "            \"animatedTextureFrameRate\" \"30\" ",
        "        }",
        "    }",
        "}",
        "",
    });

    public static void Register()
    {
        TestRunner.Add("Animation: the water02 refract material animates $normalmap at 28 fps (shipped file, backslash paths)", () =>
        {
            const string water = "Refract\r\n{\r\n\t$normalMap liquids\\ripplingwater_normal\r\n\t$dudvMap effects\\flat_normal\r\n\t$refractAmount 0.05\r\n\t$blurAmount 0\r\n\t$refractTint \"[1 1.3 1]\"\r\n\t$model 1\r\n\t$noCull 1\r\n\t\r\n\t$envMap env_cubemap\r\n\t$envMapTint \"[1 1 1]\"\r\n\t\r\n\t$center \"[0.5 0.5]\"\r\n\t$scale \"[6 6]\"\r\n\t$angle 135\r\n\t$translate \"[0 0]\"\r\n\t\r\n\t\r\n\tProxies\r\n\t{\r\n\t\tLinearRamp\r\n\t\t{\r\n\t\t\trate 0.04\r\n\t\t\tresultVar \"$translate[1]\"\r\n\t\t}\r\n\t\tTextureTransform\r\n\t\t{\r\n\t\t\tcenterVar $center\r\n\t\t\tscaleVar $scale\r\n\t\t\trotateVar $angle\r\n\t\t\ttranslateVar $translate\r\n\t\t\tresultVar $bumpTransform\r\n\t\t}\r\n\t\tAnimatedTexture\r\n\t\t{\r\n\t\t\tanimatedTextureVar $normalMap\r\n\t\t\tanimatedTextureFrameNumVar $bumpFrame\r\n\t\t\tanimatedTextureFrameRate 28.00\r\n\t\t}\r\n\t}\r\n}";
            var vmt = Vmt.Parse(water, "water02");
            Dictionary<string, float> framerates = AnimatedTextureProxies.ParseFramerates(vmt);

            Assert.Equal(28f, framerates["$normalmap"]);
            Assert.Equal(1, framerates.Count);
        });

        TestRunner.Add("Animation: MaterialModifyAnimated plays $basetexture (animatedflare_1.vmt)", () =>
        {
            Dictionary<string, float> framerates = AnimatedTextureProxies.ParseFramerates(Vmt.Parse(AnimatedFlare, "animatedflare_1"));

            Assert.Equal(1, framerates.Count);
            Assert.Equal(30f, framerates[BaseTextureKey]);
        });

        TestRunner.Add("Animation: the flare still parses as before (shader, texture, additive)", () =>
        {
            var vmt = Vmt.Parse(AnimatedFlare, "animatedflare_1");

            Assert.Equal("unlitgeneric", vmt.Shader);
            Assert.Equal("effects/lensFlare/animatedflare_1", vmt.GetString(BaseTextureKey));
            Assert.True(vmt.GetBool("$additive"));
            Assert.False(vmt.Has("$translucent"), "commented out");
        });

        TestRunner.Add("Animation: AnimatedTexture is still understood", () =>
        {
            var vmt = Vmt.Parse(
                "\"vertexlitgeneric\" { \"proxies\" { \"AnimatedTexture\" { \"animatedtexturevar\" \"$basetexture\" \"animatedtextureframenumvar\" \"$frame\" \"animatedtextureframerate\" \"12\" } } }",
                "t");

            Assert.Equal(12f, AnimatedTextureProxies.ParseFramerates(vmt)[BaseTextureKey]);
        });

        TestRunner.Add("Animation: proxy and texture names are case-insensitive, fractional rates work", () =>
        {
            var vmt = Vmt.Parse(
                "\"unlitgeneric\" { \"Proxies\" { \"MATERIALMODIFYANIMATED\" { \"AnimatedTextureVar\" \"$BaseTexture\" \"AnimatedTextureFrameRate\" \"7.5\" } } }",
                "t");

            Assert.Equal(7.5f, AnimatedTextureProxies.ParseFramerates(vmt)[BaseTextureKey]);
        });

        TestRunner.Add("Animation: a missing or invalid frame rate falls back to the default", () =>
        {
            var missing = Vmt.Parse("\"unlitgeneric\" { \"proxies\" { \"materialmodifyanimated\" { \"animatedtexturevar\" \"$basetexture\" } } }", "t");
            var invalid = Vmt.Parse("\"unlitgeneric\" { \"proxies\" { \"animatedtexture\" { \"animatedtexturevar\" \"$basetexture\" \"animatedtextureframerate\" \"fast\" } } }", "t");

            Assert.Equal(AnimatedTextureProxies.DefaultFramerate, AnimatedTextureProxies.ParseFramerates(missing)[BaseTextureKey]);
            Assert.Equal(AnimatedTextureProxies.DefaultFramerate, AnimatedTextureProxies.ParseFramerates(invalid)[BaseTextureKey]);
        });

        TestRunner.Add("Animation: a proxy without a texture variable is skipped", () =>
        {
            var vmt = Vmt.Parse("\"unlitgeneric\" { \"proxies\" { \"materialmodifyanimated\" { \"animatedtextureframerate\" \"30\" } } }", "t");

            Assert.Equal(0, AnimatedTextureProxies.ParseFramerates(vmt).Count);
        });

        TestRunner.Add("Animation: other proxies and materials without proxies animate nothing", () =>
        {
            var scrolling = Vmt.Parse(
                "\"unlitgeneric\" { \"proxies\" { \"texturescroll\" { \"texturescrollvar\" \"$basetexturetransform\" \"texturescrollrate\" \"1\" } } }", "t");
            var plain = Vmt.Parse("\"unlitgeneric\" { \"$basetexture\" \"x\" }", "t");

            Assert.Equal(0, AnimatedTextureProxies.ParseFramerates(scrolling).Count);
            Assert.Equal(0, AnimatedTextureProxies.ParseFramerates(plain).Count);
        });

        TestRunner.Add("Animation: base and detail textures can be animated at different speeds", () =>
        {
            var vmt = Vmt.Parse(
                "\"vertexlitgeneric\" { \"proxies\" { "
                + "\"animatedtexture\" { \"animatedtexturevar\" \"$basetexture\" \"animatedtextureframerate\" \"24\" } "
                + "\"materialmodifyanimated\" { \"animatedtexturevar\" \"$detail\" \"animatedtextureframerate\" \"10\" } } }",
                "t");
            Dictionary<string, float> framerates = AnimatedTextureProxies.ParseFramerates(vmt);

            Assert.Equal(24f, framerates[BaseTextureKey]);
            Assert.Equal(10f, framerates["$detail"]);
        });

        TestRunner.Add("Animation: the flare's 23 frames of 1024x512 become a 4x6 atlas with one empty cell", () =>
        {
            AtlasLayout layout = AtlasLayout.For(23, 1024, 512);

            Assert.Equal(4, layout.Columns);
            Assert.Equal(6, layout.Rows);
            Assert.Equal(23, layout.Frames);
            Assert.Equal(1, layout.EmptyCells);
            Assert.Equal(4096, layout.AtlasWidth(1024));
            Assert.Equal(3072, layout.AtlasHeight(512));
        });
    }
}
