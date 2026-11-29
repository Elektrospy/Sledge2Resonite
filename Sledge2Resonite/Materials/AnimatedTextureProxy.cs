using Elements.Core;
using FrooxEngine;
using Sledge2Resonite.Textures;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// "AnimatedTexture" and "MaterialModifyAnimated" proxies. The frames of the VTF are imported as a sprite sheet (atlas) and played by
/// an AtlasInfo (grid), a UVAtlasAnimator (drives the texture scale and offset of the material) and a
/// TimeIntDriver (counts the frame number from "animatedtextureframerate").
/// </summary>
/// <remarks>
/// Works with every material that has a texture scale and offset (see <see cref="MaterialTextureTransform"/>).
/// Such a material has one scale and offset for its main textures and, for some, one for its detail texture, so
/// the animation is applied per group: "$detail" uses the detail fields, every other texture the main fields.
/// All textures of a group must use the same atlas, or they would show different frames.
/// </remarks>
internal sealed class AnimatedTextureProxy
{
    private readonly Dictionary<string, float> framerateByProperty = new();
    private readonly Dictionary<string, AtlasLayout> layoutByProperty = new();

    /// <summary>Texture properties ("$basetexture") that an animation proxy plays.</summary>
    public static AnimatedTextureProxy Parse(Vmt material)
    {
        var result = new AnimatedTextureProxy();
        foreach (KeyValuePair<string, float> entry in AnimatedTextureProxies.ParseFramerates(material))
        {
            result.framerateByProperty[entry.Key] = entry.Value;
        }

        return result;
    }

    public bool IsAnimated(string property) => framerateByProperty.ContainsKey(property);

    /// <summary>Called when a texture of <paramref name="property"/> was imported as an atlas with <paramref name="layout"/>.</summary>
    public void RegisterAtlas(string property, AtlasLayout layout) => layoutByProperty[property] = layout;

    /// <summary>
    /// The atlas the texture of <paramref name="property"/> was imported with, or <see cref="AtlasLayout.None"/>.
    /// Textures made from another texture (an emission map from the albedo) use this to follow its animation.
    /// </summary>
    public AtlasLayout GetLayout(string property) =>
        layoutByProperty.TryGetValue(property, out AtlasLayout layout) ? layout : AtlasLayout.None;

    /// <summary>
    /// Creates the animation components. Returns whether the main and the detail offset are driven now, so
    /// that a TextureScroll proxy does not fight over the same field.
    /// </summary>
    public async Task<(bool Main, bool Detail)> ApplyAsync(Slot slot, Component material)
    {
        bool main = false;
        bool detail = false;
        MaterialTextureTransform transform = MaterialTextureTransform.For(material);

        foreach (KeyValuePair<string, float> entry in framerateByProperty)
        {
            bool isDetail = entry.Key == "$detail";
            AtlasLayout layout = GetLayout(entry.Key);
            if (!layout.IsAtlas || (isDetail ? detail : main))
            {
                continue;
            }

            if (isDetail ? !transform.SupportsDetail : !transform.SupportsMain)
            {
                ModLog.Info($"Animation of '{entry.Key}' skipped: {material.GetType().Name} has no " +
                            $"{(isDetail ? "detail " : string.Empty)}texture scale and offset");
                continue;
            }

            await default(ToWorld);
            try
            {
                CreateAnimation(
                    slot, layout, entry.Value,
                    isDetail ? transform.DetailScale : transform.Scale,
                    isDetail ? transform.DetailOffset : transform.Offset);
                if (isDetail)
                {
                    detail = true;
                }
                else
                {
                    main = true;
                }
            }
            catch (System.Exception ex)
            {
                ModLog.Error($"Creating the texture animation for '{entry.Key}' failed: {ex.Message}");
            }

            await default(ToBackground);
        }

        return (main, detail);
    }

    private static void CreateAnimation(Slot slot, AtlasLayout layout, float framerate, IField<float2> scale, IField<float2> offset)
    {
        // The atlas lays the frames out in a grid, left to right and top to bottom, like AtlasInfo expects.
        // GridFrames matters when the last row is not full.
        AtlasInfo atlas = slot.AttachComponent<AtlasInfo>();
        ComponentReflection.SetValue(atlas, "GridSize", new int2(layout.Columns, layout.Rows));
        ComponentReflection.SetValue(atlas, "GridFrames", layout.Frames);

        UVAtlasAnimator animator = slot.AttachComponent<UVAtlasAnimator>();
        ComponentReflection.SetTarget(animator, "AtlasInfo", atlas);
        ComponentReflection.SetTarget(animator, "ScaleField", scale);
        ComponentReflection.SetTarget(animator, "OffsetField", offset);

        TimeIntDriver driver = slot.AttachComponent<TimeIntDriver>();
        ComponentReflection.SetValue(driver, "Scale", framerate);
        ComponentReflection.SetValue(driver, "Repeat", layout.Frames);
        ComponentReflection.SetTarget(driver, "Target", ComponentReflection.Get(animator, "Frame"));

        ModLog.Info($"AnimatedTexture: {layout.Frames} frames ({layout.Columns}x{layout.Rows} grid) at {framerate} fps");
    }
}
