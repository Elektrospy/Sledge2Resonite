using Sledge2Resonite.Importing;
using Sledge2Resonite.Materials;
using Sledge2Resonite.Valve;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Sledge2Resonite.Tests;

internal static class MaterialTests
{
    private const string Normal = "normal";

    private sealed class FakeConverter : IMaterialConverter
    {
        public Task ConvertAsync(Vmt material, string materialName, IImportProgress progress, IMaterialDestination destination = null) => Task.CompletedTask;
    }

    private static Vmt Material(string parameters) =>
        Vmt.Parse("\"vertexlitgeneric\" { " + parameters + " }", "t");

    public static void Register()
    {
        // --- registry ----------------------------------------------------------------------------
        TestRunner.Add("registry: shader names match case-insensitively and ignore surrounding spaces", () =>
        {
            var vertexLit = new FakeConverter();
            var registry = new MaterialConverterRegistry(new FakeConverter()).Register("VertexLitGeneric", vertexLit);

            Assert.True(ReferenceEquals(vertexLit, registry.Resolve("vertexlitgeneric", out bool lower)));
            Assert.False(lower, "fallback for exact name");
            Assert.True(ReferenceEquals(vertexLit, registry.Resolve("  VERTEXLITGENERIC ", out bool upper)));
            Assert.False(upper, "fallback for upper case");
        });

        TestRunner.Add("registry: an alias resolves to the same converter as its target", () =>
        {
            var lightmapped = new FakeConverter();
            var registry = new MaterialConverterRegistry(new FakeConverter())
                .Register("lightmappedgeneric", lightmapped)
                .RegisterAlias("lightmapped_dx9", "LightmappedGeneric");

            Assert.True(ReferenceEquals(lightmapped, registry.Resolve("lightmapped_dx9", out bool isFallback)));
            Assert.False(isFallback);
        });

        TestRunner.Add("registry: an alias can point at another alias", () =>
        {
            var converter = new FakeConverter();
            var registry = new MaterialConverterRegistry(new FakeConverter())
                .Register("a", converter)
                .RegisterAlias("b", "a")
                .RegisterAlias("c", "b");

            Assert.True(ReferenceEquals(converter, registry.Resolve("c", out _)));
        });

        TestRunner.Add("registry: unknown, empty and missing shader names get the fallback", () =>
        {
            var fallback = new FakeConverter();
            var registry = new MaterialConverterRegistry(fallback).Register("known", new FakeConverter());

            foreach (string shader in new[] { "unknown", "", "   ", null, Vmt.FailedToLoad })
            {
                Assert.True(ReferenceEquals(fallback, registry.Resolve(shader, out bool isFallback)), $"'{shader}'");
                Assert.True(isFallback, $"'{shader}' flag");
            }

            Assert.False(registry.TryGet("unknown", out _), "TryGet does not fall back");
        });

        TestRunner.Add("registry: bad registrations are rejected", () =>
        {
            var registry = new MaterialConverterRegistry(new FakeConverter()).Register("a", new FakeConverter());

            Assert.Throws<ArgumentException>(() => registry.Register("A", new FakeConverter()), "duplicate name");
            Assert.Throws<ArgumentException>(() => registry.RegisterAlias("a", "a"), "alias already taken");
            Assert.Throws<ArgumentException>(() => registry.RegisterAlias("b", "missing"), "unknown target");
            Assert.Throws<ArgumentException>(() => registry.Register(" ", new FakeConverter()), "empty name");
            Assert.Throws<ArgumentNullException>(() => registry.Register("c", null), "null converter");
            Assert.Throws<ArgumentNullException>(() => new MaterialConverterRegistry(null), "null fallback");
            Assert.Equal("a", string.Join(",", registry.Names), "failed registrations leave no trace");
        });

        // --- alpha usage -------------------------------------------------------------------------
        TestRunner.Add("alpha usage: an empty material is opaque", () =>
        {
            Assert.Equal(AlphaUsage.None, AlphaUsage.FromEnvmapMaskRules(Material("")));
        });

        TestRunner.Add("alpha usage: $alphatest takes the reference, which is ignored without it", () =>
        {
            AlphaUsage clipped = AlphaUsage.FromEnvmapMaskRules(Material("\"$alphatest\" \"1\" \"$alphatestreference\" \".35\""));
            Assert.True(clipped.AlphaTest);
            Assert.Floats(new[] { .35f }, new[] { clipped.AlphaTestReference.Value });

            AlphaUsage noReference = AlphaUsage.FromEnvmapMaskRules(Material("\"$alphatest\" \"1\""));
            Assert.True(noReference.AlphaTest);
            Assert.Null(noReference.AlphaTestReference, "no reference given");

            AlphaUsage notClipped = AlphaUsage.FromEnvmapMaskRules(Material("\"$alphatest\" \"0\" \"$alphatestreference\" \".35\""));
            Assert.False(notClipped.AlphaTest);
            Assert.Null(notClipped.AlphaTestReference, "reference without $alphatest");
        });

        TestRunner.Add("alpha usage: $translucent", () =>
        {
            Assert.True(AlphaUsage.FromEnvmapMaskRules(Material("\"$translucent\" \"1\"")).Translucent);
            Assert.False(AlphaUsage.FromEnvmapMaskRules(Material("\"$translucent\" \"0\"")).Translucent);
        });

        TestRunner.Add("alpha usage: envmap mask channel comes from the base or the normal map alpha", () =>
        {
            AlphaUsage baseAlpha = AlphaUsage.FromEnvmapMaskRules(Material("\"$basealphaenvmapmask\" \"1\""));
            Assert.True(baseAlpha.BaseAlphaIsSpecularMask, "base");
            Assert.False(baseAlpha.NormalAlphaIsSpecularMask, "base only");

            AlphaUsage normalAlpha = AlphaUsage.FromEnvmapMaskRules(Material("\"$normalmapalphaenvmapmask\" \"1\""));
            Assert.True(normalAlpha.NormalAlphaIsSpecularMask, Normal);
            Assert.False(normalAlpha.BaseAlphaIsSpecularMask, "normal only");

            AlphaUsage typo = AlphaUsage.FromEnvmapMaskRules(Material("\"$normalalphaenvmapmask\" \"1\""));
            Assert.True(typo.NormalAlphaIsSpecularMask, "typo spelling");
        });

        TestRunner.Add("alpha usage: ReadOpacity leaves the specular mask flags off", () =>
        {
            AlphaUsage usage = AlphaUsage.ReadOpacity(Material("\"$translucent\" \"1\" \"$basealphaenvmapmask\" \"1\""));
            Assert.True(usage.Translucent);
            Assert.False(usage.BaseAlphaIsSpecularMask);
        });

        TestRunner.Add("phong alpha rules: without $phong they are the envmap rules", () =>
        {
            Vmt vmt = Material("\"$bumpmap\" \"n\" \"$basemapalphaphongmask\" \"1\" \"$basealphaenvmapmask\" \"1\"");
            Assert.Equal(AlphaUsage.FromEnvmapMaskRules(Material("\"$basealphaenvmapmask\" \"1\"")), AlphaUsage.FromPhongRules(vmt));
        });

        TestRunner.Add("phong alpha rules: a bump mapped phong material masks with the normal map alpha", () =>
        {
            AlphaUsage usage = AlphaUsage.FromPhongRules(Material("\"$phong\" \"1\" \"$bumpmap\" \"n\""));
            Assert.True(usage.NormalAlphaIsSpecularMask, Normal);
            Assert.False(usage.BaseAlphaIsSpecularMask, "base");

            AlphaUsage normalmapKey = AlphaUsage.FromPhongRules(Material("\"$phong\" \"1\" \"$normalmap\" \"n\""));
            Assert.True(normalmapKey.NormalAlphaIsSpecularMask, "$normalmap spelling");
        });

        TestRunner.Add("phong alpha rules: $basemapalphaphongmask moves the mask to the base alpha", () =>
        {
            AlphaUsage usage = AlphaUsage.FromPhongRules(Material("\"$phong\" \"1\" \"$bumpmap\" \"n\" \"$basemapalphaphongmask\" \"1\""));
            Assert.True(usage.BaseAlphaIsSpecularMask, "base");
            Assert.False(usage.NormalAlphaIsSpecularMask, Normal);
        });

        TestRunner.Add("phong alpha rules: no normal map and no mask flag means no mask; opacity is kept", () =>
        {
            AlphaUsage usage = AlphaUsage.FromPhongRules(Material("\"$phong\" \"1\" \"$translucent\" \"1\""));
            Assert.False(usage.BaseAlphaIsSpecularMask, "base");
            Assert.False(usage.NormalAlphaIsSpecularMask, Normal);
            Assert.True(usage.Translucent, "translucent");
        });

        TestRunner.Add("phong alpha rules: an explicit envmap mask on the base alpha is not overridden", () =>
        {
            AlphaUsage usage = AlphaUsage.FromPhongRules(Material("\"$phong\" \"1\" \"$bumpmap\" \"n\" \"$basealphaenvmapmask\" \"1\""));
            Assert.True(usage.BaseAlphaIsSpecularMask, "base");
            Assert.False(usage.NormalAlphaIsSpecularMask, Normal);
        });

        // --- specular settings -------------------------------------------------------------------
        TestRunner.Add("specular: envmap rules take $envmaptint, in both vector notations", () =>
        {
            Assert.Null(SpecularSettings.FromEnvmapRules(Material("")).Tint, "no tint");

            var floats = SpecularSettings.FromEnvmapRules(Material("\"$envmaptint\" \"[.5 .25 1]\"")).Tint.Value;
            Assert.Floats(new[] { .5f, .25f, 1f }, new[] { floats.R, floats.G, floats.B });

            var bytes = SpecularSettings.FromEnvmapRules(Material("\"$envmaptint\" \"{255 0 51}\"")).Tint.Value;
            Assert.Floats(new[] { 1f, 0f, .2f }, new[] { bytes.R, bytes.G, bytes.B });
        });

        TestRunner.Add("specular: phong rules ignore phong parameters without $phong 1", () =>
        {
            SpecularSettings settings = SpecularSettings.FromPhongRules(Material("\"$phongtint\" \"[1 0 0]\" \"$phongboost\" \"3\" \"$envmaptint\" \"[.5 .5 .5]\""));
            Assert.Floats(new[] { .5f, .5f, .5f }, new[] { settings.Tint.Value.R, settings.Tint.Value.G, settings.Tint.Value.B });
        });

        TestRunner.Add("specular: $phongtint wins over $envmaptint and $phongboost scales the result", () =>
        {
            var tint = SpecularSettings.FromPhongRules(Material("\"$phong\" \"1\" \"$phongtint\" \"[.5 .25 0]\" \"$envmaptint\" \"[1 1 1]\"")).Tint.Value;
            Assert.Floats(new[] { .5f, .25f, 0f }, new[] { tint.R, tint.G, tint.B }, "tint");

            var envFallback = SpecularSettings.FromPhongRules(Material("\"$phong\" \"1\" \"$envmaptint\" \"[.2 .4 .6]\" \"$phongboost\" \"2\"")).Tint.Value;
            Assert.Floats(new[] { .4f, .8f, 1f }, new[] { envFallback.R, envFallback.G, envFallback.B }, "boosted env tint stops at 1");

            var boostOnly = SpecularSettings.FromPhongRules(Material("\"$phong\" \"1\" \"$phongboost\" \"2\"")).Tint.Value;
            Assert.Floats(new[] { 1f, 1f, 1f }, new[] { boostOnly.R, boostOnly.G, boostOnly.B }, "boost of the default stops at 1");
        });

        TestRunner.Add("specular: a large $phongboost does not push the specular color far above 1", () =>
        {
            // a waterfall material: $phongboost 15 with $envmaptint [.9 .9 .9] used to give 13.5
            var tint = SpecularSettings.FromPhongRules(Material(
                "\"$phong\" \"1\" \"$phongboost\" \"15\" \"$envmaptint\" \"[.9 .9 .9]\"")).Tint.Value;
            Assert.Floats(new[] { 1f, 1f, 1f }, new[] { tint.R, tint.G, tint.B }, "clamped");

            // a boost below 1 still darkens
            var dim = SpecularSettings.FromPhongRules(Material(
                "\"$phong\" \"1\" \"$phongboost\" \".5\" \"$envmaptint\" \"[.8 .8 .8]\"")).Tint.Value;
            Assert.Floats(new[] { .4f, .4f, .4f }, new[] { dim.R, dim.G, dim.B }, "dimmed");
        });

        TestRunner.Add("specular: plain $phong 1 keeps the material default; negative boost is clamped to zero", () =>
        {
            Assert.Null(SpecularSettings.FromPhongRules(Material("\"$phong\" \"1\"")).Tint, "no tint, no boost");

            var black = SpecularSettings.FromPhongRules(Material("\"$phong\" \"1\" \"$phongboost\" \"-3\"")).Tint.Value;
            Assert.Floats(new[] { 0f, 0f, 0f }, new[] { black.R, black.G, black.B });
        });

        TestRunner.Add("alpha usage: the keys it reads are marked as read", () =>
        {
            Vmt vmt = Material("\"$alphatest\" \"1\" \"$basealphaenvmapmask\" \"1\" \"$normalalphaenvmapmask\" \"0\" \"$rimlight\" \"1\"");
            AlphaUsage.FromEnvmapMaskRules(vmt);
            Assert.Equal("$rimlight", string.Join(",", vmt.UnreadKeys));
        });
    }
}
