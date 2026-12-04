using Sledge2Resonite.Materials;
using Sledge2Resonite.Valve;

namespace Sledge2Resonite.Tests;

internal static class StaticTransformTests
{
    private static Vmt Material(string parameters) => Vmt.Parse("\"vertexlitgeneric\" { " + parameters + " }", "t");

    private static UvScaleOffset? MainOf(string parameters, bool flip = false) =>
        StaticTransformSettings.FromVmt(Material(parameters), flip).Main;

    public static void Register()
    {
        TestRunner.Add("Static transform: $detailscale is folded into the detail transform instead of being overwritten", () =>
        {
            Vmt material = Material("\"$detailscale\" \"[4 4]\" \"$detailtexturetransform\" \"center 0 0 scale 2 2 rotate 0 translate 0.25 0\"");
            UvScaleOffset detail = StaticTransformSettings.FromVmt(material, false).Detail.Value;
            Assert.Floats(new[] { 8f, 8f, 1f, 0f }, new[] { detail.ScaleX, detail.ScaleY, detail.OffsetX, detail.OffsetY });
            UvScaleOffset direct = StaticTransformSettings.ApplyDetailScale(new UvScaleOffset(2f, 2f, 0.25f, 0f), new[] { 4f, 4f });
            Assert.Floats(new[] { 8f, 8f, 1f, 0f }, new[] { direct.ScaleX, direct.ScaleY, direct.OffsetX, direct.OffsetY });
        });

        TestRunner.Add("Static transform: a broken $detailscale leaves the detail transform alone", () =>
        {
            var transform = new UvScaleOffset(2f, 2f, 0.5f, 0f);
            Assert.Equal(transform, StaticTransformSettings.ApplyDetailScale(transform, new[] { 0f, 1f }));
            Assert.Equal(transform, StaticTransformSettings.ApplyDetailScale(transform, new[] { float.NaN, 1f }));
            Assert.Equal(transform, StaticTransformSettings.ApplyDetailScale(transform, null));
        });

        TestRunner.Add("Static transform: no transform gives nothing to apply", () =>
        {
            StaticTransformSettings settings = StaticTransformSettings.FromVmt(Material("\"$basetexture\" \"x\""), false);
            Assert.Null(settings.Main, "main");
            Assert.Null(settings.Detail, "detail");
        });

        TestRunner.Add("Static transform: an identity transform is skipped", () =>
        {
            Assert.Null(MainOf("\"$basetexturetransform\" \"center .5 .5 scale 1 1 rotate 0 translate 0 0\""));
        });

        TestRunner.Add("Static transform: scale about the centre becomes an offset", () =>
        {
            // uv * 2 + 0.5 * (1 - 2) keeps the centre of the texture where it was
            UvScaleOffset t = MainOf("\"$basetexturetransform\" \"center .5 .5 scale 2 2 rotate 0 translate 0 0\"").Value;
            Assert.Floats(new[] { 2f, 2f, -.5f, -.5f }, new[] { t.ScaleX, t.ScaleY, t.OffsetX, t.OffsetY });
        });

        TestRunner.Add("Static transform: scale about the origin has no offset", () =>
        {
            UvScaleOffset t = MainOf("\"$basetexturetransform\" \"center 0 0 scale 4 4\"").Value;
            Assert.Floats(new[] { 4f, 4f, 0f, 0f }, new[] { t.ScaleX, t.ScaleY, t.OffsetX, t.OffsetY });
        });

        TestRunner.Add("Static transform: translate is added to the offset", () =>
        {
            UvScaleOffset t = MainOf("\"$basetexturetransform\" \"center .5 .5 scale 1 1 translate .25 .1\"").Value;
            Assert.Floats(new[] { 1f, 1f, .25f, .1f }, new[] { t.ScaleX, t.ScaleY, t.OffsetX, t.OffsetY });
        });

        TestRunner.Add("Static transform: flipping V mirrors the centre and the translate only", () =>
        {
            UvScaleOffset t = MainOf("\"$basetexturetransform\" \"center .25 .25 scale 2 2 translate .1 .2\"", flip: true).Value;
            // x as before: .25 * -1 + .1; y: (1 - 2) * (1 - .25) - .2
            Assert.Floats(new[] { 2f, 2f, -.15f, -.95f }, new[] { t.ScaleX, t.ScaleY, t.OffsetX, t.OffsetY });
        });

        TestRunner.Add("Static transform: flipping V keeps a centred scale where it was", () =>
        {
            UvScaleOffset t = MainOf("\"$basetexturetransform\" \"center .5 .5 scale 2 3\"", flip: true).Value;
            Assert.Floats(new[] { 2f, 3f, -.5f, -1f }, new[] { t.ScaleX, t.ScaleY, t.OffsetX, t.OffsetY });
        });

        TestRunner.Add("Static transform: the base texture transform wins over the bump transform", () =>
        {
            StaticTransformSettings settings = StaticTransformSettings.FromVmt(Material(
                "\"$bumptransform\" \"center 0 0 scale 3 3\" \"$basetexturetransform\" \"center 0 0 scale 2 2\""), false);
            Assert.Equal(2f, settings.Main.Value.ScaleX, "scale");
            Assert.True(settings.Notes.Count == 1, "the ignored bump transform is reported");
        });

        TestRunner.Add("Static transform: the bump transform is used when it is the only one", () =>
        {
            Assert.Equal(5.25f, MainOf("\"$bumptransform\" \"center 0 0 scale 5.25 5.25\"").Value.ScaleX);
        });

        TestRunner.Add("Static transform: an equal bump transform is not reported", () =>
        {
            StaticTransformSettings settings = StaticTransformSettings.FromVmt(Material(
                "\"$bumptransform\" \"center 0 0 scale 2 2\" \"$basetexturetransform\" \"center 0 0 scale 2 2\""), false);
            Assert.True(settings.Notes.Count == 0, "no note");
        });

        TestRunner.Add("Static transform: rotation is reported and the rest still applies", () =>
        {
            StaticTransformSettings settings = StaticTransformSettings.FromVmt(
                Material("\"$basetexturetransform\" \"center 0 0 scale 2 2 rotate 90\""), false);
            Assert.Equal(2f, settings.Main.Value.ScaleX, "scale");
            Assert.True(settings.Notes.Count == 1, "rotation note");
        });

        TestRunner.Add("Static transform: the detail transform is separate from the main one", () =>
        {
            StaticTransformSettings settings = StaticTransformSettings.FromVmt(Material(
                "\"$detailtexturetransform\" \"center 0 0 scale 8 8\""), false);
            Assert.Null(settings.Main, "main");
            Assert.Equal(8f, settings.Detail.Value.ScaleX, "detail scale");
        });

        TestRunner.Add("Static transform: a single scale value applies to both axes", () =>
        {
            UvScaleOffset t = MainOf("\"$basetexturetransform\" \"center 0 0 scale 3\"").Value;
            Assert.Floats(new[] { 3f, 3f }, new[] { t.ScaleX, t.ScaleY });
        });
    }
}
