using Elements.Core;
using FrooxEngine;
using Renderite.Shared;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Importing;
using Sledge2Resonite.Textures;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Converter for the Refract shader (water, glass). Resonite has no refraction material that takes two normal
/// maps, so this builds a transparent PBS metallic material instead:
/// "$normalmap" / "$bumpmap" -> NormalMap, "$normalmap2" -> DetailNormalMap,
/// "$refracttinttexture" -> albedo, "$refracttint" -> albedo color, "TextureScroll" proxies -> Panner2D.
/// </summary>
internal sealed class RefractParser : IMaterialConverter
{
    private const float TintAlpha = 0.6f;
    private const float WaterSmoothness = 0.9f;

    public async Task ConvertAsync(Vmt material, string materialName)
    {
        await default(ToWorld);
        Slot slot = Engine.Current.WorldManager.FocusedWorld.AddSlot("Material: " + materialName);
        slot.PositionInFrontOfUser();
        PBS_Metallic pbs = slot.CreateMaterialOrb<PBS_Metallic>();
        pbs.BlendMode.Value = BlendMode.Alpha;
        pbs.Metallic.Value = 0f;
        pbs.Smoothness.Value = WaterSmoothness;
        if (ValveVectorParser.TryParseFloat3(material.GetString("$refracttint"), out float3 tint))
        {
            pbs.AlbedoColor.Value = new colorX(new float4(tint.x, tint.y, tint.z, TintAlpha));
        }
        else
        {
            pbs.AlbedoColor.Value = new colorX(new float4(1f, 1f, 1f, TintAlpha));
        }

        await default(ToBackground);

        AnimatedTextureProxy animated = AnimatedTextureProxy.Parse(material);
        await AssignTextureAsync(material, slot, animated, "$normalmap", TextureRole.Normal, texture => pbs.NormalMap.Target = texture);
        await AssignTextureAsync(material, slot, animated, "$bumpmap", TextureRole.Normal, texture => pbs.NormalMap.Target = texture);
        await AssignTextureAsync(material, slot, animated, "$normalmap2", TextureRole.Normal, texture => pbs.DetailNormalMap.Target = texture);
        await AssignTextureAsync(material, slot, animated, "$refracttinttexture", TextureRole.Albedo, texture => pbs.AlbedoTexture.Target = texture);

        (bool mainAnimated, bool detailAnimated) = await animated.ApplyAsync(slot, pbs);
        (bool mainScrolled, bool detailScrolled) = await TextureScroll.ApplyAsync(slot, material, pbs, mainAnimated, detailAnimated);
        await StaticTextureTransform.ApplyAsync(
            material, pbs, mainAnimated, mainAnimated || mainScrolled, detailAnimated, detailAnimated || detailScrolled);
    }

    private static async Task AssignTextureAsync(
        Vmt material, Slot slot, AnimatedTextureProxy animated, string property, TextureRole role,
        System.Action<StaticTexture2D> assign)
    {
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
        if (role == TextureRole.Normal)
        {
            role = TextureRoleResolver.ForNormalMap(name, vtf, false);
        }

        StaticTexture2D texture;
        AtlasLayout atlas = animated.IsAnimated(property) ? TextureFactory.GetAtlasLayout(vtf) : AtlasLayout.None;
        if (atlas.IsAtlas)
        {
            texture = await TextureFactory.AttachAtlasTextureAsync(slot, vtf, name, role);
            animated.RegisterAtlas(property, atlas);
        }
        else
        {
            texture = await TextureFactory.AttachTextureAsync(slot, vtf, name, role);
        }

        await WorldThread.RunAsync(() => assign(texture));
    }
}
