using Sledge2Resonite.Materials;
using Sledge2Resonite.Valve;
using System.Linq;

namespace Sledge2Resonite.Tests;

internal static class DetailBlendTests
{
    private const string ModeLabel = "mode ";

    private static readonly float[] White = { 1f, 1f, 1f };

    private static PbsSettings Pbs(string parameters)
    {
        Vmt vmt = Vmt.Parse("\"vertexlitgeneric\" { \"$basetexture\" \"a/b\" " + parameters + " }", "t");
        return PbsSettings.FromVmt(vmt, AlphaUsage.FromEnvmapMaskRules(vmt), SpecularSettings.FromEnvmapRules(vmt));
    }

    public static void Register()
    {
        TestRunner.Add("detail blend: mode 0 at full factor is native without notes", () =>
        {
            DetailPlan plan = DetailBlend.Plan(0, 1f, null);
            Assert.Equal(DetailSupport.Native, plan.Support);
            Assert.True(plan.UsesSlot);
            Assert.Equal(0, plan.Notes.Count);
            Assert.Equal(DetailSupport.Native, DetailBlend.Plan(0, 1f, White).Support);
        });

        TestRunner.Add("detail blend: modes the slot cannot express leave the detail out and say which mode", () =>
        {
            foreach (int mode in new[] { 1, 2, 3, 4, 5, 6, 8, 9, 10, 11 })
            {
                DetailPlan plan = DetailBlend.Plan(mode, 1f, null);
                Assert.Equal(DetailSupport.Unsupported, plan.Support, ModeLabel + mode);
                Assert.False(plan.UsesSlot, ModeLabel + mode);
                Assert.Equal(1, plan.Notes.Count, ModeLabel + mode);
                Assert.True(plan.Notes[0].Contains("$detailblendmode " + mode), "note names mode " + mode);
            }
        });

        TestRunner.Add("detail blend: mode 7 is approximated and logged", () =>
        {
            DetailPlan plan = DetailBlend.Plan(7, 1f, null);
            Assert.Equal(DetailSupport.Approximated, plan.Support);
            Assert.True(plan.UsesSlot);
            Assert.Equal(1, plan.Notes.Count);
        });

        TestRunner.Add("detail blend: unknown modes are unsupported, not a crash", () =>
        {
            Assert.Equal(DetailSupport.Unsupported, DetailBlend.Plan(12, 1f, null).Support);
            Assert.Equal(DetailSupport.Unsupported, DetailBlend.Plan(-1, 1f, null).Support);
            Assert.Equal(DetailSupport.Unsupported, DetailBlend.Plan(99, 1f, null).Support);
        });

        TestRunner.Add("detail blend: every one of the 12 modes has an answer", () =>
        {
            Assert.Equal(12, DetailBlend.ModeCount);
            int used = Enumerable.Range(0, DetailBlend.ModeCount).Count(m => DetailBlend.Plan(m, 1f, null).UsesSlot);
            Assert.Equal(2, used, "only modes 0 and 7 use the slot");
        });

        TestRunner.Add("detail blend: a factor below 1 is applied in full and logged, a factor of 0 drops the detail", () =>
        {
            DetailPlan half = DetailBlend.Plan(0, 0.5f, null);
            Assert.Equal(DetailSupport.Approximated, half.Support);
            Assert.True(half.UsesSlot);
            Assert.True(half.Notes.Single().Contains("$detailblendfactor"));

            DetailPlan none = DetailBlend.Plan(0, 0f, null);
            Assert.False(none.UsesSlot);
            Assert.Equal(DetailSupport.Unsupported, none.Support);

            Assert.Equal(DetailSupport.Native, DetailBlend.Plan(0, 1.0004f, null).Support);
        });

        TestRunner.Add("detail blend: a tint other than white is logged, white or missing is not", () =>
        {
            DetailPlan tinted = DetailBlend.Plan(0, 1f, new[] { 0.5f, 1f, 1f });
            Assert.Equal(DetailSupport.Approximated, tinted.Support);
            Assert.True(tinted.Notes.Single().Contains("$detailtint"));
            Assert.Equal(0, DetailBlend.Plan(0, 1f, White).Notes.Count);
            Assert.Equal(0, DetailBlend.Plan(0, 1f, null).Notes.Count);
        });

        TestRunner.Add("detail blend: several differences give one note each, the worst support wins", () =>
        {
            DetailPlan plan = DetailBlend.Plan(7, 0.5f, new[] { 0.2f, 0.2f, 0.2f });
            Assert.Equal(DetailSupport.Approximated, plan.Support);
            Assert.Equal(3, plan.Notes.Count);
        });

        TestRunner.Add("pbs settings: a plain $detail keeps the texture and has no notes", () =>
        {
            PbsSettings settings = Pbs("\"$detail\" \"c/d\"");
            Assert.True(settings.Detail.UsesSlot);
            Assert.Equal(0, settings.Detail.Mode);
            Assert.True(settings.Textures.Any(t => t.Key == "$detail"));
            Assert.True(settings.NeedsDetailOrHeight);
            Assert.False(settings.UseDualSided);
        });

        TestRunner.Add("pbs settings: an unsupported blend mode drops the detail texture, so it is not loaded", () =>
        {
            PbsSettings settings = Pbs("\"$detail\" \"c/d\" \"$detailblendmode\" 1 \"$nocull\" 1");
            Assert.False(settings.Detail.UsesSlot);
            Assert.False(settings.Textures.Any(t => t.Key == "$detail"));
            Assert.True(settings.Textures.Any(t => t.Key == "$basetexture"));
            Assert.False(settings.NeedsDetailOrHeight);
            Assert.True(settings.UseDualSided, "without a detail map the double sided material is possible again");
        });

        TestRunner.Add("pbs settings: the detail keys are read, so they are not reported as unread", () =>
        {
            Vmt vmt = Vmt.Parse(
                "\"vertexlitgeneric\" { \"$basetexture\" \"a/b\" \"$detail\" \"c/d\" \"$detailblendmode\" 0 " +
                "\"$detailblendfactor\" .5 \"$detailtint\" \"[.5 .5 .5]\" }", "t");
            PbsSettings settings = PbsSettings.FromVmt(vmt, AlphaUsage.FromEnvmapMaskRules(vmt), SpecularSettings.FromEnvmapRules(vmt));
            Assert.Equal(DetailSupport.Approximated, settings.Detail.Support);
            var unread = UnreadParameterReport.Find(vmt).ToList();
            Assert.False(unread.Contains("$detailblendmode"), "blend mode read");
            Assert.False(unread.Contains("$detailblendfactor"), "blend factor read");
            Assert.False(unread.Contains("$detailtint"), "tint read");
        });

        TestRunner.Add("pbs settings: a material without $detail has no detail plan", () =>
        {
            Assert.Null(Pbs("").Detail);
        });
    }
}
