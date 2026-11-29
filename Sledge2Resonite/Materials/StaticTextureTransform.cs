using Elements.Core;
using FrooxEngine;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Applies the fixed texture transforms of a VMT ("$basetexturetransform" and friends) as the scale and offset of the
/// Resonite material. The rules are in <see cref="StaticTransformSettings"/>.
/// </summary>
internal static class StaticTextureTransform
{
    /// <summary>
    /// Call after the animation and scroll proxies, passing what they drive: a driven field cannot be written, and
    /// the proxy wins. An animation drives scale and offset, a scroll only the offset.
    /// </summary>
    public static async Task ApplyAsync(
        Vmt material, Component target,
        bool mainScaleDriven, bool mainOffsetDriven, bool detailScaleDriven, bool detailOffsetDriven)
    {
        StaticTransformSettings settings = StaticTransformSettings.FromVmt(material, ModSettings.FlipTransformVertical);
        foreach (string note in settings.Notes)
        {
            ModLog.Info($"Texture transform: {note}");
        }

        if (settings.Main == null && settings.Detail == null)
        {
            return;
        }

        MaterialTextureTransform fields = MaterialTextureTransform.For(target);
        await WorldThread.RunAsync(() =>
        {
            Apply(settings.Main, "main", fields.Scale, fields.Offset, mainScaleDriven, mainOffsetDriven, target);
            Apply(settings.Detail, "detail", fields.DetailScale, fields.DetailOffset, detailScaleDriven, detailOffsetDriven, target);
        });
    }

    private static void Apply(
        UvScaleOffset? transform, string group, IField<float2> scale, IField<float2> offset,
        bool scaleDriven, bool offsetDriven, Component target)
    {
        if (transform is not UvScaleOffset value)
        {
            return;
        }

        if (scale == null || offset == null)
        {
            ModLog.Info($"Static {group} texture transform skipped: {target.GetType().Name} has no {group} texture scale and offset");
            return;
        }

        if (scaleDriven || offsetDriven)
        {
            ModLog.Info($"Static {group} texture transform skipped for the field an animation or scroll already drives");
        }

        if (!scaleDriven)
        {
            scale.Value = new float2(value.ScaleX, value.ScaleY);
        }

        if (!offsetDriven)
        {
            offset.Value = new float2(value.OffsetX, value.OffsetY);
        }
    }
}
