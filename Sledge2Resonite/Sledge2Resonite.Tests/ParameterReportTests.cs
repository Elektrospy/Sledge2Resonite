using Sledge2Resonite.Importing;
using Sledge2Resonite.Materials;
using Sledge2Resonite.Valve;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Sledge2Resonite.Tests;

internal static class ParameterReportTests
{
    private const string Vertexlitgeneric = "vertexlitgeneric";
    private const string BaseTextureLine = "\"$basetexture\" \"x\"";

    private static Vmt Material(string parameters, string shader = "lightmappedgeneric") =>
        Vmt.Parse("\"" + shader + "\" { " + parameters + " }", "t");

    private static PbsSettings Pbs(Vmt vmt) =>
        PbsSettings.FromVmt(vmt, AlphaUsage.FromEnvmapMaskRules(vmt), SpecularSettings.FromEnvmapRules(vmt));

    /// <summary>Records what the base class does around a conversion.</summary>
    private sealed class RecordingConverter : SourceMaterialConverter
    {
        private readonly bool fail;

        public RecordingConverter(bool fail = false)
        {
            this.fail = fail;
        }

        public List<string> Events { get; } = new();

        protected override Task ConvertCoreAsync(Vmt material, string materialName, IImportProgress progress, IMaterialDestination destination)
        {
            Events.Add("convert");
            if (fail)
            {
                throw new InvalidOperationException("conversion failed");
            }

            return Task.CompletedTask;
        }

        protected override void ReportUnreadParameters(Vmt material, string materialName) => Events.Add("report");
    }

    public static void Register()
    {
        // --- the report ---------------------------------------------------------------------------
        TestRunner.Add("report: MarkRead removes a parameter from the unread keys, whatever its case", () =>
        {
            Vmt vmt = Material("\"$rimlight\" 1 \"$Foo\" 2");
            vmt.MarkRead("$RIMLIGHT");
            Assert.Equal("$foo", string.Join(",", vmt.UnreadKeys));
        });

        TestRunner.Add("report: compile flags and physics parameters are not worth reporting", () =>
        {
            Vmt vmt = Material("\"%compilenolight\" 1 \"$surfaceprop\" \"concrete\" \"$rimlight\" 1 \"%keywords\" \"x\" \"$model\" 1");
            Assert.Equal("$rimlight", string.Join(",", UnreadParameterReport.Find(vmt)));
        });

        TestRunner.Add("report: nothing unread gives no line", () =>
        {
            Vmt vmt = Material("\"$basetexture\" \"x\" \"$surfaceprop\" \"metal\"");
            vmt.GetString("$basetexture");
            Assert.Null(UnreadParameterReport.Describe(vmt, "t"));
        });

        TestRunner.Add("report: the line names material, shader, count and keys in file order", () =>
        {
            Vmt vmt = Material("\"$zeta\" 1 \"$alpha1\" 2 \"$basetexture\" \"x\"", Vertexlitgeneric);
            vmt.GetString("$basetexture");
            Assert.Equal(
                "Material 'wall' (vertexlitgeneric): 2 parameters not converted: $zeta, $alpha1",
                UnreadParameterReport.Describe(vmt, "wall"));

            Vmt single = Material("\"$rimlight\" 1", Vertexlitgeneric);
            Assert.Equal(
                "Material 'm' (vertexlitgeneric): 1 parameter not converted: $rimlight",
                UnreadParameterReport.Describe(single, "m"));
        });

        TestRunner.Add("report: a long list is cut after the limit", () =>
        {
            string parameters = string.Join(" ", Enumerable.Range(1, UnreadParameterReport.MaxListed + 5).Select(i => $"\"$p{i}\" 1"));
            string line = UnreadParameterReport.Describe(Material(parameters), "t");
            Assert.True(line.Contains($"{UnreadParameterReport.MaxListed + 5} parameters not converted"), "count is the full count");
            Assert.True(line.EndsWith($"$p{UnreadParameterReport.MaxListed} and 5 more"), "tail: " + line);
            Assert.False(line.Contains($"$p{UnreadParameterReport.MaxListed + 1},"), "keys past the limit are not listed");
        });

        // --- the converter base -------------------------------------------------------------------
        TestRunner.Add("converter base: the report comes after the conversion", () =>
        {
            var converter = new RecordingConverter();
            converter.ConvertAsync(Material(BaseTextureLine), "t", NoImportProgress.Instance).GetAwaiter().GetResult();
            Assert.Equal("convert,report", string.Join(",", converter.Events));
        });

        TestRunner.Add("converter base: a failed conversion is not reported and the error reaches the caller", () =>
        {
            var converter = new RecordingConverter(fail: true);
            Assert.Throws<InvalidOperationException>(
                () => converter.ConvertAsync(Material(BaseTextureLine), "t", NoImportProgress.Instance).GetAwaiter().GetResult());
            Assert.Equal("convert", string.Join(",", converter.Events));
        });

        // --- PBS settings ---------------------------------------------------------------------------
        TestRunner.Add("pbs settings: a bare material keeps every default", () =>
        {
            PbsSettings settings = Pbs(Material(BaseTextureLine));
            Assert.Equal("x", settings.BaseTexture);
            Assert.Null(settings.SpecularMask);
            Assert.Null(settings.AlbedoColor);
            Assert.Null(settings.DetailScale);
            Assert.Null(settings.EmissionTint);
            Assert.Null(settings.HeightScale);
            Assert.False(settings.Emission);
            Assert.False(settings.SsBump);
        });

        TestRunner.Add("pbs settings: textures keep the file order, paths are trimmed, empty ones are left out", () =>
        {
            PbsSettings settings = Pbs(Material(
                "\"$normalmap\" \" a/n \" \"$basetexture\" \"a/b\" \"$bumpmap\" \"a/m\" \"$detail\" \"\" \"$envmapmask\" \"a/e\""));
            Assert.Equal(
                "$normalmap=a/n,$basetexture=a/b,$bumpmap=a/m",
                string.Join(",", settings.Textures.Select(texture => texture.Key + "=" + texture.Value)));
        });

        TestRunner.Add("pbs settings: the specular mask is $envmapmask, with $specmap_texture as the fallback", () =>
        {
            Assert.Equal("m", Pbs(Material("\"$envmapmask\" \"m\" \"$specmap_texture\" \"s\"")).SpecularMask);
            Assert.Equal("s", Pbs(Material("\"$specmap_texture\" \"s\"")).SpecularMask);
        });

        TestRunner.Add("pbs settings: $color reads brackets as 0-1 and braces as 0-255", () =>
        {
            Assert.Floats(new[] { .5f, .25f, 1f }, Pbs(Material("\"$color\" \"[.5 .25 1]\"")).AlbedoColor, "brackets");
            Assert.Floats(new[] { 1f, 0f, .2f }, Pbs(Material("\"$color\" \"{255 0 51}\"")).AlbedoColor, "braces");
        });

        TestRunner.Add("pbs settings: $detailscale takes one value for both axes or a pair, and ignores nonsense", () =>
        {
            Assert.Floats(new[] { 4f, 4f }, Pbs(Material("\"$detailscale\" \"4\"")).DetailScale, "single value");
            Assert.Floats(new[] { 4f, 2f }, Pbs(Material("\"$detailscale\" \"[4 2]\"")).DetailScale, "pair");
            Assert.Null(Pbs(Material("\"$detailscale\" \"wide\"")).DetailScale, "nonsense");
        });

        TestRunner.Add("pbs settings: emission, its tint, the height scale and ssbump", () =>
        {
            PbsSettings settings = Pbs(Material(
                "\"$selfillum\" 1 \"$selfillumtint\" \"[1 .5 0]\" \"$pomscale\" \".02\" \"$ssbump\" 1"));
            Assert.True(settings.Emission, "emission");
            Assert.Floats(new[] { 1f, .5f, 0f }, settings.EmissionTint, "tint");
            Assert.Floats(new[] { .02f }, new[] { settings.HeightScale ?? -1f }, "height scale");
            Assert.True(settings.SsBump, "ssbump");
        });

        TestRunner.Add("pbs settings: an unusable emission tint reads as missing", () =>
        {
            Assert.Null(Pbs(Material("\"$selfillum\" 1 \"$selfillumtint\" \"glowy\"")).EmissionTint);
        });

        TestRunner.Add("pbs settings: dual sided is chosen for alpha clip, or for all when the setting is on", () =>
        {
            PbsSettings clip = Pbs(Material("\"$basetexture\" \"a/b\" \"$nocull\" 1 \"$alphatest\" 1"));
            Assert.True(clip.ChooseDualSided(false));
            PbsSettings opaque = Pbs(Material("\"$basetexture\" \"a/b\" \"$nocull\" 1"));
            Assert.False(opaque.ChooseDualSided(false));
            Assert.True(opaque.ChooseDualSided(true));
            PbsSettings plain = Pbs(Material("\"$basetexture\" \"a/b\" \"$alphatest\" 1"));
            Assert.False(plain.ChooseDualSided(true));
            PbsSettings detail = Pbs(Material("\"$basetexture\" \"a/b\" \"$detail\" \"c/d\" \"$nocull\" 1 \"$alphatest\" 1"));
            Assert.False(detail.ChooseDualSided(true));
        });

        // --- what is left over --------------------------------------------------------------------
        TestRunner.Add("pbs settings: $nocull asks for the double sided material, and is read", () =>
        {
            Vmt vmt = Material("\"$basetexture\" \"a/b\" \"$nocull\" 1");
            PbsSettings settings = Pbs(vmt);
            Assert.True(settings.DoubleSided);
            Assert.True(settings.UseDualSided);
            Assert.Equal(0, UnreadParameterReport.Find(vmt).Count);

            Assert.False(Pbs(Material("\"$basetexture\" \"a/b\"")).DoubleSided);
            Assert.False(Pbs(Material("\"$basetexture\" \"a/b\"")).UseDualSided);
        });

        TestRunner.Add("pbs settings: detail and height maps keep the single sided material, which has their slots", () =>
        {
            Assert.False(Pbs(Material("\"$basetexture\" \"a/b\" \"$nocull\" 1 \"$detail\" \"a/d\"")).UseDualSided);
            Assert.False(Pbs(Material("\"$basetexture\" \"a/b\" \"$nocull\" 1 \"$normalmap2\" \"a/n\"")).UseDualSided);
            Assert.False(Pbs(Material("\"$basetexture\" \"a/b\" \"$nocull\" 1 \"$heightmap\" \"a/h\"")).UseDualSided);
            Assert.True(Pbs(Material("\"$basetexture\" \"a/b\" \"$nocull\" 1 \"$bumpmap\" \"a/n\"")).UseDualSided);
        });

        TestRunner.Add("pbs settings: only the parameters nothing converts stay unread", () =>
        {
            Vmt vmt = Material(@"
                ""$basetexture"" ""a/b"" ""$bumpmap"" ""a/n"" ""$ssbump"" 1 ""$color"" ""[1 1 1]""
                ""$detail"" ""a/d"" ""$detailscale"" 4 ""$detailblendmode"" 1 ""$detailblendfactor"" .5
                ""$selfillum"" 1 ""$selfillumtint"" ""[1 1 1]"" ""$pomscale"" .01
                ""$envmapmask"" ""a/e"" ""$envmaptint"" ""[1 1 1]"" ""$envmap"" ""env_cubemap""
                ""$alphatest"" 1 ""$alphatestreference"" .3 ""$translucent"" 0
                ""$surfaceprop"" ""metal"" ""%compilenolight"" 1");
            Pbs(vmt);

            Assert.Equal(
                "$envmap",
                string.Join(",", UnreadParameterReport.Find(vmt)));
        });

        TestRunner.Add("pbs settings: the phong rules mark their parameters as read too", () =>
        {
            Vmt vmt = Material("\"$phong\" 1 \"$phongtint\" \"[1 1 1]\" \"$phongboost\" 2 \"$phongexponent\" 20", Vertexlitgeneric);
            PbsSettings.FromVmt(vmt, AlphaUsage.FromPhongRules(vmt), SpecularSettings.FromPhongRules(vmt));
            Assert.Equal("$phongexponent", string.Join(",", UnreadParameterReport.Find(vmt)));
        });
    }
}
