using Sledge2Resonite.Materials;
using Sledge2Resonite.Valve;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Sledge2Resonite.Tests;

internal static class MaterialTests
{
    private sealed class FakeConverter : IMaterialConverter
    {
        public Task ConvertAsync(Vmt material, string materialName) => Task.CompletedTask;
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
            Assert.True(normalAlpha.NormalAlphaIsSpecularMask, "normal");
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

        TestRunner.Add("alpha usage: the keys it reads are marked as read", () =>
        {
            Vmt vmt = Material("\"$alphatest\" \"1\" \"$basealphaenvmapmask\" \"1\" \"$normalalphaenvmapmask\" \"0\" \"$rimlight\" \"1\"");
            AlphaUsage.FromEnvmapMaskRules(vmt);
            Assert.Equal("$rimlight", string.Join(",", vmt.UnreadKeys));
        });
    }
}
