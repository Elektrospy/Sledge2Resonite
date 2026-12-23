using Elements.Core;
using FrooxEngine;
using Renderite.Shared;
using Sledge2Resonite.Importing;
using Sledge2Resonite.Textures;
using Sledge2Resonite.Valve;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// <para>Converter for the Water shader. Builds a transparent PBS metallic material from <see cref="WaterSettings"/>:
/// the normal map, the fog color as tint, a high smoothness. Animated normal maps (<c>$bumpframe</c> with an
/// <c>AnimatedTexture</c> proxy) and scrolling work as for the other PBS conversions.</para>
///
/// Why not <c>RefractMaterial</c> or <c>FresnelMaterial</c> (both inspected in the supplied engine build):
/// <c>RefractMaterial</c> has one normal map, no tint at all and its scale and offset fields are called
/// <c>NormalTextureScale</c> and <c>NormalTextureOffset</c>; <c>FresnelMaterial</c> carries a tint but does not
/// refract and its fields are <c>FarTextureScale</c> and friends. Neither has the <c>TextureScale</c> and
/// <c>TextureOffset</c> pair that the animation, scroll and transform helpers drive (found by name), so water with
/// them would lose its animated ripples, which are the main thing about Source water. The PBS material keeps them.
/// <para>Refraction and the depth fade are not reproduced.</para>
/// </summary>
internal sealed class WaterParser : SourceMaterialConverter
{
    protected override async Task ConvertCoreAsync(Vmt material, string materialName, IImportProgress progress, IMaterialDestination destination)
    {
        WaterSettings settings = WaterSettings.FromVmt(material);

        await default(ToWorld);
        Slot slot = MaterialSlot.Open(materialName, progress, destination);
        PBS_Metallic pbs = destination == null
            ? slot.CreateMaterialOrb<PBS_Metallic>()
            : slot.AttachComponent<PBS_Metallic>();
        pbs.BlendMode.Value = settings.Alpha < 1f ? BlendMode.Alpha : BlendMode.Opaque;
        pbs.Metallic.Value = 0f;
        pbs.Smoothness.Value = WaterSettings.Smoothness;
        float[] tint = settings.Tint ?? new[] { 1f, 1f, 1f };
        pbs.AlbedoColor.Value = new colorX(new float4(tint[0], tint[1], tint[2], settings.Alpha));

        await progress.AttachAsync(slot);
        await default(ToBackground);

        AnimatedTextureProxy animated = AnimatedTextureProxy.Parse(material);
        progress.Report(ImportPhases.Textures.Start, "Textures");
        await RefractParser.AssignTextureAsync(material, slot, animated, "$normalmap", TextureRole.Normal, texture => pbs.NormalMap.Target = texture);
        await RefractParser.AssignTextureAsync(material, slot, animated, "$bumpmap", TextureRole.Normal, texture => pbs.NormalMap.Target = texture);
        await RefractParser.AssignTextureAsync(material, slot, animated, "$basetexture", TextureRole.Albedo, texture => pbs.AlbedoTexture.Target = texture);

        progress.Report(ImportPhases.Finish.Start, "Animation and scrolling");
        await TextureProxies.ApplyAsync(slot, material, pbs, animated);
    }
}
