using Sledge2Resonite.Materials;
using Sledge2Resonite.Valve;
using System.Linq;

namespace Sledge2Resonite.Tests;

internal static class WaterTests
{
    private static WaterSettings Settings(string parameters) =>
        WaterSettings.FromVmt(Vmt.Parse("\"Water\" { " + parameters + " }", "t"));

    public static void Register()
    {
        TestRunner.Add("Water: the normal map is $normalmap, otherwise $bumpmap", () =>
        {
            Assert.Equal("dev/water_normal", Settings("\"$normalmap\" \"dev/water_normal\" \"$bumpmap\" \"x\"").NormalMap);
            Assert.Equal("dev/bump", Settings("\"$bumpmap\" \"dev/bump\"").NormalMap);
            Assert.Null(Settings("\"$abovewater\" 1").NormalMap);
        });

        TestRunner.Add("Water: the fog color (0-255 in braces) is the tint", () =>
        {
            WaterSettings settings = Settings("\"$fogcolor\" \"{ 51 102 204 }\" \"$refracttint\" \"[1 0 0]\"");

            Assert.Floats(new[] { 0.2f, 0.4f, 0.8f }, settings.Tint);
        });

        TestRunner.Add("Water: without a fog color $refracttint and then $color are the tint", () =>
        {
            Assert.Floats(new[] { 1f, 0.5f, 0f }, Settings("\"$refracttint\" \"[1 .5 0]\" \"$color\" \"[0 0 0]\"").Tint);
            Assert.Floats(new[] { 0f, 1f, 0f }, Settings("\"$color\" \"[0 1 0]\"").Tint);
            Assert.Null(Settings("\"$normalmap\" \"a\"").Tint);
        });

        TestRunner.Add("Water: cheap water with only a base texture is opaque, real water is see through", () =>
        {
            Assert.Equal(1f, Settings("\"$basetexture\" \"water/cheap\"").Alpha);
            Assert.Equal(WaterSettings.TintAlpha, Settings("\"$basetexture\" \"b\" \"$normalmap\" \"n\"").Alpha);
            Assert.Equal(WaterSettings.TintAlpha, Settings("\"$fogcolor\" \"[0 0 1]\"").Alpha);
        });

        TestRunner.Add("Water: reading the settings consumes exactly what the conversion uses", () =>
        {
            var vmt = Vmt.Parse(
                "\"Water\" { \"$normalmap\" \"n\" \"$basetexture\" \"b\" \"$fogcolor\" \"[0 0 1]\" \"$refractamount\" .2 \"$bottommaterial\" \"m\" }", "t");
            WaterSettings.FromVmt(vmt);

            string[] unread = vmt.UnreadKeys.ToArray();
            Assert.True(unread.Contains("$refractamount") && unread.Contains("$bottommaterial"), "the rest is reported");
            Assert.False(unread.Contains("$normalmap") || unread.Contains("$basetexture") || unread.Contains("$fogcolor"), "read keys are not");
        });

        TestRunner.Add("Water: has its own converter and no longer falls back", () =>
        {
            Assert.True(ShaderNames.Primary.Contains("water"));
            Assert.False(ShaderNames.Aliases.ContainsKey("water"), "water is primary, not an alias");
        });
    }
}
