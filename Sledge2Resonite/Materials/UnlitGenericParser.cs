using Elements.Core;
using FrooxEngine;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Importing;
using Sledge2Resonite.Textures;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Converter for the unlit shaders: UnlitGeneric, UnlitTwoTexture, Sprite and (with a fixed blend) Modulate.
/// The result is an UnlitMaterial:
/// "$basetexture" -> Texture, "$color" and "$alpha" -> TintColor, "$additive" / "$translucent" / "$alphatest" ->
/// BlendMode, "$nocull" -> double sided, "$vertexcolor" -> vertex colors,
/// "AnimatedTexture" and "MaterialModifyAnimated" proxies -> sprite sheet animation, "TextureScroll" -> Panner2D.
/// </summary>
internal sealed class UnlitGenericParser : SourceMaterialConverter
{
    private readonly UnlitBlend? forcedBlend;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnlitGenericParser"/> class.
    /// </summary>
    /// <param name="forcedBlend">For shaders that always blend one way, whatever the parameters say.</param>
    public UnlitGenericParser(UnlitBlend? forcedBlend = null)
    {
        this.forcedBlend = forcedBlend;
    }

    protected override async Task ConvertCoreAsync(Vmt material, string materialName, IImportProgress progress, IMaterialDestination destination)
    {
        UnlitSettings settings = UnlitSettings.FromVmt(material, forcedBlend);

        await default(ToWorld);
        Slot slot = MaterialSlot.Open(materialName, progress, destination);
        UnlitMaterial unlit = destination == null
            ? slot.CreateMaterialOrb<UnlitMaterial>()
            : slot.AttachComponent<UnlitMaterial>();
        ApplySettings(unlit, settings);
        await progress.AttachAsync(slot);
        await default(ToBackground);

        if (material.Shader == "unlittwotexture" && material.Has("$texture2"))
        {
            ModLog.Info("UnlitTwoTexture: the second texture ($texture2) has no equivalent and is skipped");
        }

        var sheet = destination as MaterialSlot;
        AnimatedTextureProxy animated = sheet is { ParticleSheet: true }
            ? AnimatedTextureProxy.None
            : AnimatedTextureProxy.Parse(material, isSurface: false);
        progress.Report(ImportPhases.Textures.Start, "Texture");
        await AssignTextureAsync(material, slot, unlit, animated, sheet?.FrameLayout);

        progress.Report(ImportPhases.Finish.Start, "Animation and scrolling");
        await TextureProxies.ApplyAsync(slot, material, unlit, animated);
    }

    private static void ApplySettings(UnlitMaterial unlit, UnlitSettings settings)
    {
        unlit.BlendMode.Value = settings.Blend switch
        {
            UnlitBlend.Cutout => BlendMode.Cutout,
            UnlitBlend.Alpha => BlendMode.Alpha,
            UnlitBlend.Additive => BlendMode.Additive,
            UnlitBlend.Multiply => BlendMode.Multiply,
            _ => BlendMode.Opaque,
        };

        if (settings.AlphaCutoff is float cutoff)
        {
            unlit.AlphaCutoff.Value = cutoff;
        }

        float[] rgb = settings.TintRgb;
        unlit.TintColor.Value = new colorX(new float4(rgb[0], rgb[1], rgb[2], settings.TintAlpha));

        if (settings.DoubleSided)
        {
            unlit.Sidedness.Value = Sidedness.Double;
        }

        unlit.UseVertexColors.Value = settings.UseVertexColors;
    }

    private static async Task AssignTextureAsync(Vmt material, Slot slot, UnlitMaterial unlit, AnimatedTextureProxy animated, AtlasLayout? frameLayout)
    {
        const string property = "$basetexture";

        string path = material.GetString(property);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (!SledgeAssetCache.TryGetTextureByPath(path, out VtfFile vtf))
        {
            ModLog.Info($"Texture {TexturePathResolver.GetTextureName(path)} is not available, the material is imported without it");
            return;
        }

        string key = TexturePathResolver.GetTextureKey(path);
        StaticTexture2D texture = frameLayout is { } layout
            ? await TextureFactory.AttachAtlasTextureAsync(slot, vtf, key, TextureRole.Albedo, layout)
            : await animated.AttachTextureAsync(slot, property, vtf, key, TextureRole.Albedo);

        await WorldThread.RunAsync(() => unlit.Texture.Target = texture);
    }
}
