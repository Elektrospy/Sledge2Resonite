using Elements.Core;
using FrooxEngine;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// "TextureScroll" proxies become a Panner2D that drives the texture offset of the material:
/// "$bumptransform" / "$basetexturetransform" / "$texturetransform" -> the main texture offset,
/// "$bumptransform2" / "$detailtexturetransform" -> the detail texture offset.
/// "texturescrollrate" is the speed and "texturescrollangle" (degrees) the direction.
/// </summary>
internal static class TextureScroll
{
    /// <summary>
    /// Applies texture scrolling proxies from the material to matching texture offsets.
    /// </summary>
    /// <param name="target">The material to scroll. Any material with a texture offset works.</param>
    /// <returns>Whether the main and the detail offset are driven by a scroll now.</returns>
    public static async Task<(bool Main, bool Detail)> ApplyAsync(
        Slot slot, Vmt material, Component target, bool offsetInUse = false, bool detailOffsetInUse = false)
    {
        Kv1Block proxies = material.Data.GetBlock("proxies");
        if (proxies == null)
        {
            return (false, false);
        }

        bool mainScrolled = false;
        bool detailScrolled = false;

        MaterialTextureTransform transform = MaterialTextureTransform.For(target);
        IField<float2> offset = transform.Offset;
        IField<float2> detailOffset = transform.DetailOffset;

        foreach (Kv1Entry proxy in proxies.Entries)
        {
            if (!TryGetTextureScroll(proxy, out Kv1Block block))
            {
                continue;
            }

            string variable = block.TryGetValue("texturescrollvar", out string value) ? value : null;
            float2 speed = GetSpeed(block);
            IField<float2> driven = GetDrivenOffset(variable, offset, detailOffset);

            if (IsOffsetInUse(driven, offset, detailOffset, offsetInUse, detailOffsetInUse))
            {
                ModLog.Info($"TextureScroll for '{variable}' skipped, the offset is already driven by an AnimatedTexture");
                continue;
            }

            if (driven == null)
            {
                ModLog.Info($"TextureScroll for '{variable}' is not supported by {target.GetType().Name}, skipped");
                continue;
            }

            if (await TryAttachPannerAsync(slot, variable, driven, speed))
            {
                mainScrolled |= driven == offset;
                detailScrolled |= driven == detailOffset;
            }
        }

        return (mainScrolled, detailScrolled);
    }

    private static bool TryGetTextureScroll(Kv1Entry proxy, out Kv1Block block)
    {
        block = proxy.IsBlock && proxy.Key == "texturescroll" ? proxy.Block : null;
        return block != null;
    }

    private static float2 GetSpeed(Kv1Block proxy)
    {
        proxy.TryGetValue("texturescrollrate", out string rateText);
        proxy.TryGetValue("texturescrollangle", out string angleText);

        float rate = TryParse(rateText, out float parsedRate) ? parsedRate : 1f;
        float angle = TryParse(angleText, out float parsedAngle) ? parsedAngle : 0f;
        double radians = angle * Math.PI / 180.0;
        return new float2((float)(rate * Math.Cos(radians)), (float)(rate * Math.Sin(radians)));
    }

    private static IField<float2> GetDrivenOffset(
        string variable, IField<float2> offset, IField<float2> detailOffset)
    {
        return (variable ?? "").Trim().ToLowerInvariant() switch
        {
            "$bumptransform" or "$basetexturetransform" or "$texturetransform" => offset,
            "$bumptransform2" or "$detailtexturetransform" => detailOffset,
            _ => null,
        };
    }

    private static bool IsOffsetInUse(IField<float2> driven, IField<float2> offset,
        IField<float2> detailOffset, bool offsetInUse, bool detailOffsetInUse)
    {
        return driven != null
            && ((driven == offset && offsetInUse) || (driven == detailOffset && detailOffsetInUse));
    }

    private static async Task<bool> TryAttachPannerAsync(
        Slot slot, string variable, IField<float2> driven, float2 speed)
    {
        await default(ToWorld);
        try
        {
            Panner2D panner = slot.AttachComponent<Panner2D>();
            ComponentReflection.SetValue(panner, "speed", speed);
            ComponentReflection.SetTarget(panner, "target", driven);
            return true;
        }
        catch (Exception ex)
        {
            ModLog.Error($"Creating the Panner2D for '{variable}' failed: {ex.Message}");
            return false;
        }
        finally
        {
            await default(ToBackground);
        }
    }

    private static bool TryParse(string text, out float value)
    {
        value = 0;
        return text != null && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
