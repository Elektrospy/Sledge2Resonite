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
internal sealed class UnlitGenericParser : IMaterialConverter
{
    private readonly UnlitBlend? forcedBlend;

    /// <param name="forcedBlend">For shaders that always blend one way, whatever the parameters say.</param>
    public UnlitGenericParser(UnlitBlend? forcedBlend = null)
    {
        this.forcedBlend = forcedBlend;
    }

    public async Task ConvertAsync(Vmt material, string materialName)
    {
        UnlitSettings settings = UnlitSettings.FromVmt(material, forcedBlend);

        await default(ToWorld);
        Slot slot = Engine.Current.WorldManager.FocusedWorld.AddSlot("Material: " + materialName);
        slot.PositionInFrontOfUser();
        UnlitMaterial unlit = slot.CreateMaterialOrb<UnlitMaterial>();
        ApplySettings(unlit, settings);
        await default(ToBackground);

        if (material.Shader == "unlittwotexture" && material.Has("$texture2"))
        {
            ModLog.Info("UnlitTwoTexture: the second texture ($texture2) has no equivalent and is skipped");
        }

        AnimatedTextureProxy animated = AnimatedTextureProxy.Parse(material);
        await AssignTextureAsync(material, slot, unlit, animated);

        (bool mainAnimated, bool detailAnimated) = await animated.ApplyAsync(slot, unlit);
        (bool mainScrolled, bool detailScrolled) = await TextureScroll.ApplyAsync(slot, material, unlit, mainAnimated, detailAnimated);
        await StaticTextureTransform.ApplyAsync(
            material, unlit, mainAnimated, mainAnimated || mainScrolled, detailAnimated, detailAnimated || detailScrolled);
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

    private static async Task AssignTextureAsync(Vmt material, Slot slot, UnlitMaterial unlit, AnimatedTextureProxy animated)
    {
        const string property = "$basetexture";

        string path = material.GetString(property);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (!SledgeAssetCache.TryGetTextureByPath(path, out VtfFile vtf))
        {
            ModLog.Error($"Texture was not found in dictionary with name {TexturePathResolver.GetTextureName(path)}");
            return;
        }

        string name = TexturePathResolver.GetTextureName(path);
        StaticTexture2D texture;
        AtlasLayout atlas = animated.IsAnimated(property) ? TextureFactory.GetAtlasLayout(vtf) : AtlasLayout.None;
        if (atlas.IsAtlas)
        {
            texture = await TextureFactory.AttachAtlasTextureAsync(slot, vtf, name, TextureRole.Albedo);
            animated.RegisterAtlas(property, atlas);
        }
        else
        {
            texture = await TextureFactory.AttachTextureAsync(slot, vtf, name, TextureRole.Albedo);
        }

        await WorldThread.RunAsync(() => unlit.Texture.Target = texture);
    }
}
