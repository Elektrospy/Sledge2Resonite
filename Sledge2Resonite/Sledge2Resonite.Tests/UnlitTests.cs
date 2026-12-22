using Sledge2Resonite.Importing;
using Sledge2Resonite.Materials;
using Sledge2Resonite.Valve;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Sledge2Resonite.Tests;

internal static class UnlitTests
{
    private sealed class FakeConverter : IMaterialConverter
    {
        public Task ConvertAsync(Vmt material, string materialName, IImportProgress progress, IMaterialDestination destination = null) => Task.CompletedTask;
    }

    private static UnlitSettings Settings(string parameters, UnlitBlend? forced = null) =>
        UnlitSettings.FromVmt(Vmt.Parse("\"unlitgeneric\" { " + parameters + " }", "t"), forced);

    public static void Register()
    {
        // --- blend mode --------------------------------------------------------------------------
        TestRunner.Add("Unlit: the animated flare (\"$additive\" 1) is additive and untinted", () =>
        {
            UnlitSettings settings = Settings("\"$basetexture\" \"effects/lensflare/animatedflare_1\" \"$additive\" 1");

            Assert.Equal(UnlitBlend.Additive, settings.Blend);
            Assert.Floats(new[] { 1f, 1f, 1f }, settings.TintRgb);
            Assert.Equal(1f, settings.TintAlpha);
            Assert.False(settings.DoubleSided);
            Assert.False(settings.UseVertexColors);
        });

        TestRunner.Add("Unlit: SpriteCard blends and uses the particle colour without any flag, unless it is additive", () =>
        {
            UnlitSettings plain = UnlitSettings.FromVmt(Vmt.Parse("\"spritecard\" { \"$basetexture\" \"particle/smoke\" }", "t"));
            Assert.Equal(UnlitBlend.Alpha, plain.Blend);
            Assert.True(plain.UseVertexColors);

            UnlitSettings additive = UnlitSettings.FromVmt(Vmt.Parse("\"spritecard\" { \"$basetexture\" \"particle/fire\" \"$additive\" 1 }", "t"));
            Assert.Equal(UnlitBlend.Additive, additive.Blend);

            Assert.Equal(UnlitBlend.Opaque, Settings("\"$basetexture\" \"x\"").Blend);
        });

        TestRunner.Add("Unlit: no blend parameters means opaque", () =>
        {
            Assert.Equal(UnlitBlend.Opaque, Settings("\"$basetexture\" \"x\"").Blend);
        });

        TestRunner.Add("Unlit: $translucent blends, $alphatest cuts out", () =>
        {
            Assert.Equal(UnlitBlend.Alpha, Settings("\"$translucent\" 1").Blend);
            Assert.Equal(UnlitBlend.Cutout, Settings("\"$alphatest\" 1").Blend);
        });

        TestRunner.Add("Unlit: $additive wins over $translucent, which wins over $alphatest", () =>
        {
            Assert.Equal(UnlitBlend.Additive, Settings("\"$additive\" 1 \"$translucent\" 1 \"$alphatest\" 1").Blend);
            Assert.Equal(UnlitBlend.Alpha, Settings("\"$translucent\" 1 \"$alphatest\" 1").Blend);
        });

        TestRunner.Add("Unlit: a forced blend (Modulate) ignores the parameters", () =>
        {
            Assert.Equal(UnlitBlend.Multiply, Settings("\"$additive\" 1 \"$translucent\" 1", UnlitBlend.Multiply).Blend);
        });

        // --- cutoff, tint and alpha --------------------------------------------------------------
        TestRunner.Add("Unlit: alpha test reference only counts with $alphatest", () =>
        {
            Assert.Floats(new[] { 0.3f }, new[] { Settings("\"$alphatest\" 1 \"$alphatestreference\" .3").AlphaCutoff ?? -1f });
            Assert.Null(Settings("\"$alphatest\" 1").AlphaCutoff, "no reference given");
            Assert.Null(Settings("\"$alphatestreference\" .3").AlphaCutoff, "no $alphatest");
            Assert.Null(Settings("\"$translucent\" 1 \"$alphatest\" 1 \"$alphatestreference\" .3").AlphaCutoff, "translucent wins, no cutoff");
        });

        TestRunner.Add("Unlit: $color tints, byte colors are scaled, floats are not", () =>
        {
            Assert.Floats(new[] { 1f, 128 / 255f, 0f }, Settings("\"$color\" \"{255 128 0}\"").TintRgb);
            Assert.Floats(new[] { 0.5f, 0.25f, 1f }, Settings("\"$color\" \"[.5 .25 1]\"").TintRgb);
        });

        TestRunner.Add("Unlit: $alpha only applies while the material blends", () =>
        {
            Assert.Equal(0.5f, Settings("\"$translucent\" 1 \"$alpha\" .5").TintAlpha);
            Assert.Equal(0.5f, Settings("\"$additive\" 1 \"$alpha\" .5").TintAlpha);
            Assert.Equal(1f, Settings("\"$alpha\" .5").TintAlpha);
            Assert.Equal(1f, Settings("\"$alphatest\" 1 \"$alpha\" .5").TintAlpha);
            Assert.Equal(1f, Settings("\"$translucent\" 1 \"$alpha\" 7").TintAlpha, "clamped");
        });

        TestRunner.Add("Unlit: $nocull and $vertexcolor", () =>
        {
            UnlitSettings settings = Settings("\"$nocull\" 1 \"$vertexcolor\" 1");

            Assert.True(settings.DoubleSided);
            Assert.True(settings.UseVertexColors);
        });

        // --- shader names ------------------------------------------------------------------------
        TestRunner.Add("Shader names: every alias points at a primary shader and is not a primary itself", () =>
        {
            foreach (KeyValuePair<string, string> alias in ShaderNames.Aliases)
            {
                Assert.True(ShaderNames.Primary.Contains(alias.Value), $"{alias.Key} -> {alias.Value}");
                Assert.False(ShaderNames.Primary.Contains(alias.Key), $"{alias.Key} is also primary");
                Assert.Equal(alias.Key.ToLowerInvariant(), alias.Key, "lower case");
            }
        });

        TestRunner.Add("Shader names: registering all of them, like the importer does, resolves aliases to their target", () =>
        {
            var converters = ShaderNames.Primary.ToDictionary(name => name, _ => (IMaterialConverter)new FakeConverter());
            var registry = new MaterialConverterRegistry(new FakeConverter());
            foreach (KeyValuePair<string, IMaterialConverter> converter in converters)
            {
                registry.Register(converter.Key, converter.Value);
            }

            foreach (KeyValuePair<string, string> alias in ShaderNames.Aliases)
            {
                registry.RegisterAlias(alias.Key, alias.Value);
                Assert.True(ReferenceEquals(converters[alias.Value], registry.Resolve(alias.Key, out bool fallback)), alias.Key);
                Assert.False(fallback, alias.Key);
            }
        });

        TestRunner.Add("Shader names: the shipped sprite and unlit shaders are covered", () =>
        {
            foreach (string name in new[] { "unlitgeneric", "sdk_unlitgeneric", "unlittwotexture", "sprite", "spritecard", "modulate", "decalmodulate" })
            {
                Assert.True(ShaderNames.Primary.Contains(name) || ShaderNames.Aliases.ContainsKey(name), name);
            }
        });
    }
}
