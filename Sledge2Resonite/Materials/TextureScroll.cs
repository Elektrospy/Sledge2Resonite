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
            if (!proxy.IsBlock || proxy.Key != "texturescroll")
            {
                continue;
            }

            proxy.Block.TryGetValue("texturescrollvar", out string variable);
            proxy.Block.TryGetValue("texturescrollrate", out string rateText);
            proxy.Block.TryGetValue("texturescrollangle", out string angleText);

            float rate = TryParse(rateText, out float parsedRate) ? parsedRate : 1f;
            float angle = TryParse(angleText, out float parsedAngle) ? parsedAngle : 0f;
            double radians = angle * Math.PI / 180.0;
            var speed = new float2((float)(rate * Math.Cos(radians)), (float)(rate * Math.Sin(radians)));

            IField<float2> driven = (variable ?? "").Trim().ToLowerInvariant() switch
            {
                "$bumptransform" or "$basetexturetransform" or "$texturetransform" => offset,
                "$bumptransform2" or "$detailtexturetransform" => detailOffset,
                _ => null,
            };

            if (driven != null && ((driven == offset && offsetInUse) || (driven == detailOffset && detailOffsetInUse)))
            {
                ModLog.Info($"TextureScroll for '{variable}' skipped, the offset is already driven by an AnimatedTexture");
                continue;
            }

            if (driven == null)
            {
                ModLog.Info($"TextureScroll for '{variable}' is not supported by {target.GetType().Name}, skipped");
                continue;
            }

            await default(ToWorld);
            try
            {
                Panner2D panner = slot.AttachComponent<Panner2D>();
                ComponentReflection.SetValue(panner, "speed", speed);
                ComponentReflection.SetTarget(panner, "target", driven);
                mainScrolled |= driven == offset;
                detailScrolled |= driven == detailOffset;
            }
            catch (Exception ex)
            {
                ModLog.Error($"Creating the Panner2D for '{variable}' failed: {ex.Message}");
            }

            await default(ToBackground);
        }

        return (mainScrolled, detailScrolled);
    }

    private static bool TryParse(string text, out float value)
    {
        value = 0;
        return text != null && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
