using Elements.Core;
using FrooxEngine;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// "AnimatedTexture" proxies. The frames of the VTF are imported as a sprite sheet (atlas) and played by
/// an AtlasInfo (grid), a UVAtlasAnimator (drives the texture scale and offset of the material) and a
/// TimeIntDriver (counts the frame number from "animatedtextureframerate").
/// </summary>
/// <remarks>
/// A Resonite material has one scale and offset for its main textures and one for its detail texture, so the
/// animation is applied per group: "$detail" uses the detail fields, every other texture the main fields.
/// </remarks>
internal sealed class AnimatedTextureProxy
{
    private const float DefaultFramerate = 30f;

    private readonly Dictionary<string, float> framerateByProperty = new();
    private int mainFrames = 1;
    private int detailFrames = 1;

    /// <summary>Texture properties ("$basetexture") that an AnimatedTexture proxy animates.</summary>
    public static AnimatedTextureProxy Parse(Vmt material)
    {
        var result = new AnimatedTextureProxy();
        Kv1Block proxies = material.Data.GetBlock("proxies");
        if (proxies == null)
        {
            return result;
        }

        foreach (Kv1Entry proxy in proxies.Entries)
        {
            if (!proxy.IsBlock || proxy.Key != "animatedtexture")
            {
                continue;
            }

            proxy.Block.TryGetValue("animatedtexturevar", out string variable);
            proxy.Block.TryGetValue("animatedtextureframerate", out string framerateText);
            if (string.IsNullOrWhiteSpace(variable))
            {
                continue;
            }

            float framerate = float.TryParse(framerateText, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
                ? parsed
                : DefaultFramerate;
            result.framerateByProperty[variable.Trim().ToLowerInvariant()] = framerate;
        }

        return result;
    }

    public bool IsAnimated(string property) => framerateByProperty.ContainsKey(property);

    /// <summary>Called when a texture of <paramref name="property"/> was imported as an atlas of <paramref name="frames"/> frames.</summary>
    public void RegisterAtlas(string property, int frames)
    {
        if (property == "$detail")
        {
            detailFrames = frames;
        }
        else
        {
            mainFrames = frames;
        }
    }

    /// <summary>
    /// Creates the animation components. Returns whether the main and the detail offset are driven now, so
    /// that a TextureScroll proxy does not fight over the same field.
    /// </summary>
    public async Task<(bool Main, bool Detail)> ApplyAsync(
        Slot slot, IField<float2> scale, IField<float2> offset, IField<float2> detailScale, IField<float2> detailOffset)
    {
        bool main = false;
        bool detail = false;

        foreach (KeyValuePair<string, float> entry in framerateByProperty)
        {
            bool isDetail = entry.Key == "$detail";
            int frames = isDetail ? detailFrames : mainFrames;
            if (frames <= 1 || (isDetail ? detail : main))
            {
                continue;
            }

            await default(ToWorld);
            try
            {
                CreateAnimation(slot, frames, entry.Value, isDetail ? detailScale : scale, isDetail ? detailOffset : offset);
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

    private static void CreateAnimation(Slot slot, int frames, float framerate, IField<float2> scale, IField<float2> offset)
    {
        // The atlas lays the frames out in one row.
        AtlasInfo atlas = slot.AttachComponent<AtlasInfo>();
        ComponentReflection.SetValue(atlas, "GridSize", new int2(frames, 1));
        ComponentReflection.SetValue(atlas, "GridFrames", frames);

        UVAtlasAnimator animator = slot.AttachComponent<UVAtlasAnimator>();
        ComponentReflection.SetTarget(animator, "AtlasInfo", atlas);
        ComponentReflection.SetTarget(animator, "ScaleField", scale);
        ComponentReflection.SetTarget(animator, "OffsetField", offset);

        TimeIntDriver driver = slot.AttachComponent<TimeIntDriver>();
        ComponentReflection.SetValue(driver, "Scale", framerate);
        ComponentReflection.SetValue(driver, "Repeat", frames);
        ComponentReflection.SetTarget(driver, "Target", ComponentReflection.Get(animator, "Frame"));

        ModLog.Info($"AnimatedTexture: {frames} frames at {framerate} fps");
    }
}
