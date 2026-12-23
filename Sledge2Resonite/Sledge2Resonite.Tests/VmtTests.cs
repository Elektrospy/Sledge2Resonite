using Sledge2Resonite.Valve;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Tests;

internal static class VmtTests
{
    private const string BaseTextureKey = "$basetexture";
    private const string ColorKey = "$color";
    private const string PhongKey = "$phong";
    private const string Proxies = "proxies";
    private const string MissingKey = "$missing";

    public static void Register()
    {
        // --- parsing -----------------------------------------------------------------------------
        TestRunner.Add("parses shader name and lower cases keys, keeps value case", () =>
        {
            var vmt = Vmt.Parse("\"VertexLitGeneric\"\n{\n\t\"$BaseTexture\" \"Models/Props/Crate\"\n}", "t");
            Assert.Equal("vertexlitgeneric", vmt.Shader);
            Assert.Equal("Models/Props/Crate", vmt.GetString(BaseTextureKey));
            Assert.Equal("Models/Props/Crate", vmt.GetString("$BASETEXTURE"));
        });

        TestRunner.Add("ignores // comments", () =>
        {
            var vmt = Vmt.Parse("\"unlitgeneric\" { // a comment\n \"$a\" \"1\" // trailing\n // \"$b\" \"2\"\n}", "t");
            Assert.Equal("1", vmt.GetString("$a"));
            Assert.False(vmt.Has("$b"));
        });

        TestRunner.Add("does not treat backslashes in quoted paths as escapes", () =>
        {
            var vmt = Vmt.Parse("\"lightmappedgeneric\" { \"$basetexture\" \"models\\props\\x\" }", "t");
            Assert.Equal("models\\props\\x", vmt.GetString(BaseTextureKey));
        });

        TestRunner.Add("reads unquoted keys and values", () =>
        {
            var vmt = Vmt.Parse("lightmappedgeneric\n{\n$basetexture brick/wall\n$surfaceprop brick\n}", "t");
            Assert.Equal("brick/wall", vmt.GetString(BaseTextureKey));
            Assert.Equal("brick", vmt.GetString("$surfaceprop"));
        });

        TestRunner.Add("folds unquoted numbers on one line into a single value", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$color2\" .25 .25 .25 }", "t");
            Assert.Equal(".25 .25 .25", vmt.GetString("$color2"));
        });

        TestRunner.Add("does not fold a number into the next quoted pair", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { $model 1 \"$basetexture\" \"x\" }", "t");
            Assert.Equal("1", vmt.GetString("$model"));
            Assert.Equal("x", vmt.GetString(BaseTextureKey));
        });

        TestRunner.Add("last duplicate key wins", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$a\" \"1\" \"$a\" \"2\" }", "t");
            Assert.Equal("2", vmt.GetString("$a"));
            Assert.Equal(1, vmt.Parameters.Count(p => p.Key == "$a"));
        });

        TestRunner.Add("empty and garbage input load as failed_to_load without throwing", () =>
        {
            Assert.Equal(Vmt.FailedToLoad, Vmt.Parse("", "t").Shader);
            Assert.Equal(Vmt.FailedToLoad, Vmt.Parse(null, "t").Shader);
            Assert.Equal(Vmt.FailedToLoad, Vmt.Parse("}}} {{{ \"", "t").Shader);
        });

        TestRunner.Add("recovers from an unterminated quote", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\"\n{\n\"$basetexture\" \"oops\n\"$alpha\" \"0.5\"\n}", "t");
            Assert.Equal("oops", vmt.GetString(BaseTextureKey));
            Assert.True(vmt.Diagnostics.Count > 0, "diagnostic expected");
        });

        // --- conditions --------------------------------------------------------------------------
        TestRunner.Add("[$WIN32] keeps a pair, [$X360] drops it, [!$X360] keeps it", () =>
        {
            var vmt = Vmt.Parse(
                "\"vertexlitgeneric\" { \"$a\" \"1\" [$WIN32] \"$b\" \"1\" [$X360] \"$c\" \"1\" [!$X360] }", "t");
            Assert.True(vmt.Has("$a"));
            Assert.False(vmt.Has("$b"));
            Assert.True(vmt.Has("$c"));
        });

        TestRunner.Add("an unquoted [1 1 1] is a value, not a condition", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { $color [1 1 1] }", "t");
            Assert.Equal("[1 1 1]", vmt.GetString(ColorKey));
        });

        TestRunner.Add("prefixed keys: !gameconsole?$phong applies, gameconsole?$phong is dropped", () =>
        {
            var applied = Vmt.Parse("\"vertexlitgeneric\" { \"$phong\" \"0\" \"!gameconsole?$phong\" \"1\" }", "t");
            Assert.Equal(1, applied.GetInt(PhongKey));

            var dropped = Vmt.Parse("\"vertexlitgeneric\" { \"$phong\" \"0\" \"gameconsole?$phong\" \"1\" }", "t");
            Assert.Equal(0, dropped.GetInt(PhongKey));
        });

        TestRunner.Add("prefixed keys with an unknown symbol are left alone", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"mystery?$phong\" \"1\" }", "t");
            Assert.True(vmt.Has("mystery?$phong"));
            Assert.False(vmt.Has(PhongKey));
        });

        TestRunner.Add(">=dx90 block overrides surrounding values, <dx90 block is discarded", () =>
        {
            var vmt = Vmt.Parse(
                "\"lightmappedgeneric\" { \"$basetexture\" \"low\" \">=dx90\" { \"$basetexture\" \"high\" } \"<dx90\" { \"$basetexture\" \"ancient\" } }",
                "t");
            Assert.Equal("high", vmt.GetString(BaseTextureKey));
        });

        TestRunner.Add("ordinary blocks such as proxies are kept", () =>
        {
            var vmt = Vmt.Parse(
                "\"vertexlitgeneric\" { \"$basetexture\" \"x\" \"proxies\" { \"animatedtexture\" { \"animatedtexturevar\" \"$basetexture\" } } }",
                "t");
            Assert.True(vmt.GetBlock(Proxies) != null, "proxies block");
            Assert.True(vmt.GetBlock(Proxies).GetBlock("animatedtexture") != null, "nested block");
        });

        // --- patch materials ---------------------------------------------------------------------
        const string BaseVmt = "\"vertexlitgeneric\" { \"$basetexture\" \"base\" \"$color\" \"[1 1 1]\" }";

        TestRunner.Add("patch: include + insert + replace", () =>
        {
            string text = "\"patch\" { \"include\" \"materials/base.vmt\" \"insert\" { \"$alpha\" \"0.5\" \"$color\" \"[0 0 0]\" } \"replace\" { \"$basetexture\" \"patched\" \"$missing\" \"1\" } }";
            var vmt = Vmt.Parse(text, "t", path => path == "materials/base.vmt" ? BaseVmt : null);

            Assert.Equal("vertexlitgeneric", vmt.Shader);
            Assert.Equal("patched", vmt.GetString(BaseTextureKey));
            Assert.Equal("0.5", vmt.GetString("$alpha"));
            Assert.Equal("[0 0 0]", vmt.GetString(ColorKey));
            Assert.False(vmt.Has(MissingKey), "replace must not add new parameters");
        });

        TestRunner.Add("patch: missing include reports a diagnostic", () =>
        {
            var vmt = Vmt.Parse("\"patch\" { \"include\" \"nope.vmt\" }", "t", _ => null);
            Assert.True(vmt.Diagnostics.Any(d => d.Contains("nope.vmt")), "diagnostic");
        });

        TestRunner.Add("patch: self including material terminates", () =>
        {
            var vmt = Vmt.Parse("\"patch\" { \"include\" \"loop.vmt\" }", "t",
                _ => "\"patch\" { \"include\" \"loop.vmt\" }");
            Assert.True(vmt.Diagnostics.Count > 0, "diagnostic");
        });

        // --- vectors and numbers -----------------------------------------------------------------
        TestRunner.Add("{255 128 0} is a 0-255 color", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$color\" \"{255 128 0}\" }", "t");
            Assert.Floats(new[] { 1f, 128 / 255f, 0f }, vmt.GetUnitVector(ColorKey, 3), "{}");
        });

        TestRunner.Add("[1 1 1] stays white instead of being divided by 255", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$color\" \"[1 1 1]\" }", "t");
            Assert.Floats(new[] { 1f, 1f, 1f }, vmt.GetUnitVector(ColorKey, 3), "[]");
        });

        TestRunner.Add("padded vector (TF2 sniper_lens)", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$envmaptint\" \" [1 .8 .4]\" }", "t");
            Assert.Floats(new[] { 1f, .8f, .4f }, vmt.GetUnitVector("$envmaptint", 3), "padded");
        });

        TestRunner.Add("floats inside braces still count as 0-255 (Portal 2 chell_nodraw)", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$color\" \"{0.0 0.0 0.0}\" }", "t");
            Assert.Floats(new[] { 0f, 0f, 0f }, vmt.GetUnitVector(ColorKey, 3), "{0.0}");
        });

        TestRunner.Add("a single value is broadcast to gray and short vectors are padded", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$a\" \".5\" \"$b\" \"[1 0]\" }", "t");
            Assert.Floats(new[] { .5f, .5f, .5f, 1f }, vmt.GetUnitVector("$a", 4), "single");
            Assert.Floats(new[] { 1f, 0f, 1f }, vmt.GetUnitVector("$b", 3), "short");
        });

        TestRunner.Add("missing vector is null", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { }", "t");
            Assert.Null(vmt.GetUnitVector(ColorKey, 3), "absent");
        });

        TestRunner.Add("lenient numbers: stray backtick and a vector where a scalar is expected", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$detailblendfactor\" \".4`\" \"$alpha\" \".5 .5 .5\" }", "t");
            Assert.Floats(new[] { .4f }, new[] { vmt.GetFloat("$detailblendfactor", 1f) }, "backtick");
            Assert.Floats(new[] { .5f }, new[] { vmt.GetFloat("$alpha", 1f) }, "vector as scalar");
        });

        TestRunner.Add("int parsing accepts decimals, defaults on garbage", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$a\" \"1.0\" \"$b\" \"abc\" }", "t");
            Assert.Equal(1, vmt.GetInt("$a"));
            Assert.Equal(7, vmt.GetInt("$b", 7));
            Assert.Equal(3, vmt.GetInt(MissingKey, 3));
            Assert.True(vmt.GetBool("$a"));
        });

        // --- transforms --------------------------------------------------------------------------
        TestRunner.Add("full texture transform", () =>
        {
            var vmt = Vmt.Parse(
                "\"vertexlitgeneric\" { \"$basetexturetransform\" \"center .5 .5 scale 2 3 rotate 90 translate .1 .2\" }", "t");
            TextureTransform t = vmt.GetTransform("$basetexturetransform");
            Assert.Floats(new[] { .5f, .5f, 2f, 3f, 90f, .1f, .2f },
                new[] { t.Center.X, t.Center.Y, t.Scale.X, t.Scale.Y, t.RotationDegrees, t.Translate.X, t.Translate.Y });
        });

        TestRunner.Add("partial transform: single scale value applies to both axes", () =>
        {
            var vmt = Vmt.Parse(
                "\"vertexlitgeneric\" { \"$bumptransform\" \"center 0 0 scale 5.25 rotate 90 translate 0 0\" }", "t");
            TextureTransform t = vmt.GetTransform("$bumptransform");
            Assert.Floats(new[] { 5.25f, 5.25f, 90f }, new[] { t.Scale.X, t.Scale.Y, t.RotationDegrees });
        });

        TestRunner.Add("missing transform is null, defaults apply to omitted parts", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$t\" \"scale 2 2\" }", "t");
            Assert.Null(vmt.GetTransform(MissingKey), "absent");
            TextureTransform t = vmt.GetTransform("$t");
            Assert.Floats(new[] { .5f, .5f, 0f }, new[] { t.Center.X, t.Center.Y, t.RotationDegrees });
        });

        // --- bookkeeping -------------------------------------------------------------------------
        TestRunner.Add("unread keys are reported", () =>
        {
            var vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$basetexture\" \"x\" \"$phong\" \"1\" \"$rimlight\" \"1\" }", "t");
            vmt.GetString(BaseTextureKey);
            vmt.GetBool(PhongKey);
            Assert.Equal("$rimlight", string.Join(",", vmt.UnreadKeys));
        });

        TestRunner.Add("realistic material with proxies and platform conditionals", () =>
        {
            const string text = @"
""LightmappedGeneric""
{
	""$basetexture"" ""nature/dirtfloor004d""
	""$surfaceprop"" ""dirt""
	""$detail"" ""detail/dirt_detail"" // detail layer
	""$detailscale"" ""[4 4]""
	""$detailblendfactor"" "".4`""
	""$bumpmap"" ""nature/dirtfloor004d_normal""
	""$ssbump"" ""0"" [$X360]
	""!gameconsole?$envmap"" ""env_cubemap""
	"">=dx90""
	{
		""$phong"" ""1""
	}
	""Proxies""
	{
		""TextureScroll"" { ""texturescrollvar"" ""$detailtexturetransform"" ""texturescrollrate"" ""0.1"" }
	}
}";
            var vmt = Vmt.Parse(text, "dirt");
            Assert.Equal("lightmappedgeneric", vmt.Shader);
            Assert.Equal("nature/dirtfloor004d", vmt.GetString(BaseTextureKey));
            Assert.Equal("env_cubemap", vmt.GetString("$envmap"));
            Assert.Equal(1, vmt.GetInt(PhongKey));
            Assert.False(vmt.Has("$ssbump"));
            Assert.Floats(new[] { .4f }, new[] { vmt.GetFloat("$detailblendfactor") });
            Assert.True(vmt.GetBlock(Proxies) != null, Proxies);
        });
    }
}
