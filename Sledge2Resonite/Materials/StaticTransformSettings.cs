using Sledge2Resonite.Valve;
using System;
using System.Collections.Generic;

namespace Sledge2Resonite.Materials;

/// <summary>A Resonite texture scale and offset: the sampled UV is <c>uv * scale + offset</c>.</summary>
internal readonly record struct UvScaleOffset(float ScaleX, float ScaleY, float OffsetX, float OffsetY)
{
    public static UvScaleOffset Identity { get; } = new(1f, 1f, 0f, 0f);

    public bool IsIdentity => this == Identity;
}

/// <summary>
/// The fixed texture transforms of a VMT ("$basetexturetransform", "$bumptransform", "$detailtexturetransform"),
/// converted to the scale and offset a Resonite material has. Contains no engine types so it can be unit tested.
/// </summary>
/// <remarks>
/// Source applies <c>uv' = S * (uv - C) + C + T</c> (rotation aside), which is <c>uv * S + (C * (1 - S) + T)</c>.
/// A Resonite material has one scale and offset for all its main textures and one for the detail texture, so
/// the main transform comes from the first of "$basetexturetransform", "$bumptransform" and "$texturetransform"
/// that is set, and the detail transform from "$detailtexturetransform" or "$bumptransform2".
/// </remarks>
internal sealed class StaticTransformSettings
{
    private static readonly string[] MainKeys = { "$basetexturetransform", "$bumptransform", "$texturetransform" };
    private static readonly string[] DetailKeys = { "$detailtexturetransform", "$bumptransform2" };

    private readonly List<string> notes = new();

    /// <summary>The transform of the main textures, or null when there is none to apply.</summary>
    public UvScaleOffset? Main { get; private set; }

    /// <summary>The transform of the detail texture, or null when there is none to apply.</summary>
    public UvScaleOffset? Detail { get; private set; }

    /// <summary>What could not be converted (rotation, transforms that do not fit the material), for the log.</summary>
    public IReadOnlyList<string> Notes => notes;

    /// <summary>Reads the fixed main and detail texture transforms from a VMT.</summary>
    /// <param name="material">The material to read.</param>
    /// <param name="flipVertical">
    /// Whether Resonite's V axis points the other way from Source's. Only the vertical centre and translate are
    /// affected, the scale is the same either way. Chosen by the mod setting, to be confirmed in game.
    /// </param>
    public static StaticTransformSettings FromVmt(Vmt material, bool flipVertical)
    {
        var settings = new StaticTransformSettings();
        settings.Main = settings.Pick(material, MainKeys, flipVertical);
        settings.Detail = settings.Pick(material, DetailKeys, flipVertical);

        // The converter writes "$detailscale" to the detail scale first and this transform is applied after it, so
        // without this step the transform would overwrite it. Source folds "$detailscale" into the detail matrix (the
        // rows are scaled, translate included), so the combined transform is the transform times the detail scale.
        float[] detailScale = material.GetUnitVector("$detailscale", 2);
        if (settings.Detail is UvScaleOffset detail && detailScale != null)
        {
            settings.Detail = ApplyDetailScale(detail, detailScale);
        }

        return settings;
    }

    /// <summary>
    /// The detail transform with "$detailscale" folded in: <c>uv' = detailscale * (uv * S + O)</c>, so scale and offset are
    /// both multiplied by it. One value is used for both axes. A scale that is not above 0 or not a number changes nothing.
    /// </summary>
    public static UvScaleOffset ApplyDetailScale(UvScaleOffset transform, float[] detailScale)
    {
        if (detailScale == null || detailScale.Length == 0)
        {
            return transform;
        }

        float x = detailScale[0];
        float y = detailScale.Length > 1 ? detailScale[1] : x;
        if (!float.IsFinite(x) || !float.IsFinite(y) || x <= 0f || y <= 0f)
        {
            return transform;
        }

        return new UvScaleOffset(transform.ScaleX * x, transform.ScaleY * y, transform.OffsetX * x, transform.OffsetY * y);
    }

    /// <summary>Converts one transform. Source rotates about the centre before it translates.</summary>
    public static UvScaleOffset Convert(TextureTransform transform, bool flipVertical)
    {
        float sx = transform.Scale.X;
        float sy = transform.Scale.Y;
        float offsetX = (transform.Center.X * (1f - sx)) + transform.Translate.X;

        // With the V axis mirrored (v' = 1 - v) the same transform becomes
        // (1 - sy) * (1 - cy) - ty: the centre is mirrored and the translate runs the other way.
        float offsetY = flipVertical
            ? ((1f - sy) * (1f - transform.Center.Y)) - transform.Translate.Y
            : (transform.Center.Y * (1f - sy)) + transform.Translate.Y;

        return new UvScaleOffset(sx, sy, offsetX, offsetY);
    }

    private UvScaleOffset? Pick(Vmt material, string[] keys, bool flipVertical)
    {
        UvScaleOffset? picked = null;
        string pickedKey = null;

        foreach (string key in keys)
        {
            TextureTransform transform = material.GetTransform(key);
            if (transform == null)
            {
                continue;
            }

            if (Math.Abs(transform.RotationDegrees) > 1e-4f)
            {
                notes.Add($"{key}: rotation ({transform.RotationDegrees} degrees) has no equivalent and is ignored");
            }

            UvScaleOffset converted = Convert(transform, flipVertical);
            if (picked == null)
            {
                picked = converted;
                pickedKey = key;
            }
            else if (converted != picked.Value && !converted.IsIdentity)
            {
                notes.Add($"{key} differs from {pickedKey} but the material has one transform for these textures, ignored");
            }
        }

        return picked is { IsIdentity: false } ? picked : null;
    }
}
