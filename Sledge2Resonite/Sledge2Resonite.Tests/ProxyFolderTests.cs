using Sledge2Resonite.Materials;
using Sledge2Resonite.Valve;
using System.Linq;

namespace Sledge2Resonite.Tests;

internal static class ProxyFolderTests
{
    private const string AlphaKey = "$alpha";
    private const string SampleLine = "\"$a\" 1";
    private const string OverTime = "over time";

    private static Vmt Material(string parameters, string proxies) =>
        Vmt.Parse("\"vertexlitgeneric\" { \"$basetexture\" \"a/b\" " + parameters + " \"Proxies\" { " + proxies + " } }", "t");

    private static string Folded(Vmt material, string key) => material.GetString(key);

    public static void Register()
    {
        TestRunner.Add("proxies: Equals copies a scalar and a vector, and the parameter reads back", () =>
        {
            Vmt vmt = Material("\"$a\" 0.25 \"$tint\" \"[1 0.5 0.25]\" \"$alpha\" 1",
                "\"Equals\" { \"srcVar1\" \"$a\" \"resultVar\" \"$alpha\" } \"Equals\" { \"srcVar1\" \"$tint\" \"resultVar\" \"$color\" }");
            ProxyReport report = ProxyFolder.Apply(vmt);
            Assert.Equal(2, report.Folded.Count);
            Assert.Equal(0, report.Unsupported.Count);
            Assert.Equal(0.25f, vmt.GetFloat(AlphaKey));
            Assert.Floats(new[] { 1f, 0.5f, 0.25f }, vmt.GetUnitVector("$color", 3));
        });

        TestRunner.Add("proxies: Add, Subtract, Multiply and Divide work on numbers and variables", () =>
        {
            Vmt vmt = Material("\"$a\" 2 \"$b\" 0.5",
                "\"Add\" { \"srcVar1\" \"$a\" \"srcVar2\" \"$b\" \"resultVar\" \"$sum\" } " +
                "\"Subtract\" { \"srcVar1\" \"$a\" \"srcVar2\" \"1\" \"resultVar\" \"$diff\" } " +
                "\"Multiply\" { \"srcVar1\" \"$a\" \"srcVar2\" \"$b\" \"resultVar\" \"$prod\" } " +
                "\"Divide\" { \"srcVar1\" \"$a\" \"srcVar2\" \"4\" \"resultVar\" \"$quot\" }");
            ProxyFolder.Apply(vmt);
            Assert.Equal(2.5f, vmt.GetFloat("$sum"));
            Assert.Equal(1f, vmt.GetFloat("$diff"));
            Assert.Equal(1f, vmt.GetFloat("$prod"));
            Assert.Equal(0.5f, vmt.GetFloat("$quot"));
        });

        TestRunner.Add("proxies: a scalar is repeated for a vector, a byte range colour is 0 to 1", () =>
        {
            Vmt vmt = Material("\"$base\" \"{255 128 0}\"",
                "\"Multiply\" { \"srcVar1\" \"$base\" \"srcVar2\" \"0.5\" \"resultVar\" \"$color\" }");
            ProxyFolder.Apply(vmt);
            float[] color = vmt.GetUnitVector("$color", 3);
            Assert.Equal(0.5f, color[0]);
            Assert.True(color[1] > 0.25f && color[1] < 0.26f, "128/255/2");
            Assert.Equal(0f, color[2]);
        });

        TestRunner.Add("proxies: vectors of different sizes are not folded", () =>
        {
            Vmt vmt = Material("\"$a\" \"[1 1 1]\" \"$b\" \"[1 1]\"",
                "\"Add\" { \"srcVar1\" \"$a\" \"srcVar2\" \"$b\" \"resultVar\" \"$c\" }");
            ProxyReport report = ProxyFolder.Apply(vmt);
            Assert.Equal(0, report.Folded.Count);
            Assert.Equal(1, report.Unsupported.Count);
            Assert.True(report.Unsupported[0].Contains("differ in size"));
        });

        TestRunner.Add("proxies: Divide by zero is reported, not folded", () =>
        {
            Vmt vmt = Material(SampleLine, "\"Divide\" { \"srcVar1\" \"$a\" \"srcVar2\" \"0\" \"resultVar\" \"$q\" }");
            ProxyReport report = ProxyFolder.Apply(vmt);
            Assert.Equal(0, report.Folded.Count);
            Assert.True(report.Unsupported.Single().Contains("divides by zero"));
        });

        TestRunner.Add("proxies: Abs, Clamp, LessOrEqual and SelectFirstIfNonZero", () =>
        {
            Vmt vmt = Material("\"$neg\" -0.4 \"$big\" 3 \"$lo\" 10 \"$hi\" 20 \"$zero\" 0 \"$seven\" 7",
                "\"Abs\" { \"srcVar1\" \"$neg\" \"resultVar\" \"$abs\" } " +
                "\"Clamp\" { \"srcVar1\" \"$big\" \"min\" \"0\" \"max\" \"1\" \"resultVar\" \"$clamped\" } " +
                "\"LessOrEqual\" { \"srcVar1\" \"$big\" \"srcVar2\" \"5\" \"lessEqualVar\" \"$lo\" \"greaterVar\" \"$hi\" \"resultVar\" \"$pick\" } " +
                "\"SelectFirstIfNonZero\" { \"srcVar1\" \"$zero\" \"srcVar2\" \"$seven\" \"resultVar\" \"$first\" }");
            ProxyFolder.Apply(vmt);
            Assert.Equal(0.4f, vmt.GetFloat("$abs"));
            Assert.Equal(1f, vmt.GetFloat("$clamped"));
            Assert.Equal(10f, vmt.GetFloat("$pick"));
            Assert.Equal(7f, vmt.GetFloat("$first"));
        });

        TestRunner.Add("proxies: a later proxy uses the result of an earlier one, in file order", () =>
        {
            Vmt vmt = Material("\"$a\" 2",
                "\"Multiply\" { \"srcVar1\" \"$a\" \"srcVar2\" \"3\" \"resultVar\" \"$x\" } " +
                "\"Add\" { \"srcVar1\" \"$x\" \"srcVar2\" \"1\" \"resultVar\" \"$y\" }");
            ProxyFolder.Apply(vmt);
            Assert.Equal(7f, vmt.GetFloat("$y"));
        });

        TestRunner.Add("proxies: Sine is reported as time driven and keeps the value in the material", () =>
        {
            Vmt vmt = Material("\"$alpha\" 0.8",
                "\"Sine\" { \"sineperiod\" 2 \"sinemin\" 0 \"sinemax\" 1 \"resultVar\" \"$alpha\" }");
            ProxyReport report = ProxyFolder.Apply(vmt);
            Assert.Equal(0, report.Folded.Count);
            Assert.Equal(1, report.Unsupported.Count);
            Assert.True(report.Unsupported[0].Contains("Sine") || report.Unsupported[0].Contains("sine"));
            Assert.True(report.Unsupported[0].Contains(OverTime));
            Assert.True(report.Unsupported[0].Contains(AlphaKey));
            Assert.Equal(0.8f, vmt.GetFloat(AlphaKey));
        });

        TestRunner.Add("proxies: LinearRamp, noise and game driven proxies are reported with their reason", () =>
        {
            Vmt vmt = Material(SampleLine,
                "\"LinearRamp\" { \"rate\" 1 \"initialValue\" 0 \"resultVar\" \"$b\" } " +
                "\"UniformNoise\" { \"resultVar\" \"$c\" } " +
                "\"PlayerProximity\" { \"scale\" 1 \"resultVar\" \"$d\" }");
            ProxyReport report = ProxyFolder.Apply(vmt);
            Assert.Equal(3, report.Unsupported.Count);
            Assert.True(report.Unsupported[0].Contains(OverTime));
            Assert.True(report.Unsupported[1].Contains(OverTime));
            Assert.True(report.Unsupported[2].Contains("at run time"));
        });

        TestRunner.Add("proxies: whatever depends on a time driven result is not folded", () =>
        {
            Vmt vmt = Material("\"$alpha\" 0.8",
                "\"Sine\" { \"resultVar\" \"$wave\" } " +
                "\"Multiply\" { \"srcVar1\" \"$wave\" \"srcVar2\" \"2\" \"resultVar\" \"$alpha\" }");
            ProxyReport report = ProxyFolder.Apply(vmt);
            Assert.Equal(0, report.Folded.Count);
            Assert.Equal(2, report.Unsupported.Count);
            Assert.Equal(0.8f, vmt.GetFloat(AlphaKey));
        });

        TestRunner.Add("proxies: unknown proxies are reported as not supported", () =>
        {
            Vmt vmt = Material(SampleLine, "\"SomeFutureProxy\" { \"resultVar\" \"$z\" }");
            ProxyReport report = ProxyFolder.Apply(vmt);
            Assert.True(report.Unsupported.Single().Contains("not supported"));
        });

        TestRunner.Add("proxies: animation and scroll proxies are left to their own steps", () =>
        {
            Vmt vmt = Material("\"$frame\" 0",
                "\"AnimatedTexture\" { \"animatedTextureVar\" \"$basetexture\" \"animatedTextureFrameNumVar\" \"$frame\" \"animatedTextureFrameRate\" 10 } " +
                "\"TextureScroll\" { \"textureScrollVar\" \"$basetexturetransform\" \"textureScrollRate\" 1 \"textureScrollAngle\" 90 } " +
                "\"MaterialModifyAnimated\" { \"animatedTextureVar\" \"$basetexture\" }");
            Assert.True(ProxyFolder.Apply(vmt).IsEmpty);
        });

        TestRunner.Add("proxies: a missing input, a missing result or a non-number is reported, not a crash", () =>
        {
            Vmt vmt = Material(SampleLine,
                "\"Add\" { \"srcVar1\" \"$missing\" \"srcVar2\" \"1\" \"resultVar\" \"$r1\" } " +
                "\"Add\" { \"srcVar1\" \"1\" \"srcVar2\" \"1\" } " +
                "\"Add\" { \"srcVar1\" \"abc\" \"srcVar2\" \"1\" \"resultVar\" \"$r3\" }");
            ProxyReport report = ProxyFolder.Apply(vmt);
            Assert.Equal(0, report.Folded.Count);
            Assert.Equal(3, report.Unsupported.Count);
            Assert.True(report.Unsupported[0].Contains("$missing is not set"));
            Assert.True(report.Unsupported[1].Contains("no result variable"));
        });

        TestRunner.Add("proxies: a material is folded only once, so an accumulating proxy is not applied twice", () =>
        {
            Vmt vmt = Material("\"$x\" 1", "\"Add\" { \"srcVar1\" \"$x\" \"srcVar2\" \"1\" \"resultVar\" \"$x\" }");
            ProxyFolder.Apply(vmt);
            ProxyFolder.Apply(vmt);
            Assert.Equal(2f, vmt.GetFloat("$x"));
        });

        TestRunner.Add("proxies: inputs count as read, and a temporary result does not show up as unread", () =>
        {
            Vmt vmt = Material("\"$a\" 2",
                "\"Multiply\" { \"srcVar1\" \"$a\" \"srcVar2\" \"3\" \"resultVar\" \"$temp\" }");
            ProxyFolder.Apply(vmt);
            Assert.Equal(0, UnreadParameterReport.Find(vmt).Where(k => k == "$a" || k == "$temp").Count());
        });

        TestRunner.Add("proxies: a material without proxies has an empty report", () =>
        {
            Vmt vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$basetexture\" \"a/b\" }", "t");
            Assert.True(ProxyFolder.Apply(vmt).IsEmpty);
        });

        TestRunner.Add("proxies: a folded $color reaches the PBS settings", () =>
        {
            Vmt vmt = Material("\"$base\" \"[1 0.5 0.5]\"",
                "\"Multiply\" { \"srcVar1\" \"$base\" \"srcVar2\" \"0.5\" \"resultVar\" \"$color\" }");
            ProxyFolder.Apply(vmt);
            PbsSettings settings = PbsSettings.FromVmt(vmt, AlphaUsage.FromEnvmapMaskRules(vmt), SpecularSettings.FromEnvmapRules(vmt));
            Assert.Floats(new[] { 0.5f, 0.25f, 0.25f }, settings.AlbedoColor);
        });
    }
}
