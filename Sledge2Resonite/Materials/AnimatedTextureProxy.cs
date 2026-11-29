using Elements.Core;
using FrooxEngine;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Importing;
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
/// the animation is planned per group: "$detail" and "$normalmap2" use the detail fields, every other texture the
/// main fields. Every texture of a group is imported with the same grid, or they would show different frames.
/// That includes a texture whose VTF has another number of frames, or only one, which is resampled onto the grid.
/// The grid of a group comes from its "$basetexture" if that is animated, otherwise from the first animated texture.
/// </remarks>
internal sealed class AnimatedTextureProxy
{
    private readonly Dictionary<string, float> framerateByProperty = new();
    private AtlasLayout mainLayout = AtlasLayout.None;
    private AtlasLayout detailLayout = AtlasLayout.None;
    private float mainFramerate = AnimatedTextureProxies.DefaultFramerate;
    private float detailFramerate = AnimatedTextureProxies.DefaultFramerate;

    /// <summary>
    /// Reads the animation proxies and plans the grid of each texture group from the textures that were loaded
    /// into <see cref="SledgeAssetCache"/>, so call it after they are loaded and before any texture is imported.
    /// </summary>
    public static AnimatedTextureProxy Parse(Vmt material)
    {
        var result = new AnimatedTextureProxy();
        foreach (KeyValuePair<string, float> entry in AnimatedTextureProxies.ParseFramerates(material))
        {
            result.framerateByProperty[entry.Key] = entry.Value;
        }

        result.Plan(material);
        return result;
    }

    /// <summary>Whether the texture of <paramref name="property"/> uses the detail scale and offset of the material.</summary>
    public static bool IsDetailProperty(string property) => property is "$detail" or "$normalmap2";

    public bool IsAnimated(string property) => framerateByProperty.ContainsKey(property);

    /// <summary>The grid of the main textures, <see cref="AtlasLayout.None"/> when they are not animated.</summary>
    public AtlasLayout MainLayout => mainLayout;

    /// <summary>
    /// The grid the texture of <paramref name="property"/> is imported with: the one of its group, or
    /// <see cref="AtlasLayout.None"/> when the group is not animated.
    /// </summary>
    public AtlasLayout LayoutFor(string property) => IsDetailProperty(property) ? detailLayout : mainLayout;

    /// <summary>
    /// Attaches the texture of <paramref name="property"/>, as a sprite sheet in the grid of its group when the
    /// group is animated and as a single image otherwise. Ends on the world thread.
    /// </summary>
    public async Task<StaticTexture2D> AttachTextureAsync(
        Slot slot, string property, VtfFile vtf, string textureName, TextureRole role)
    {
        AtlasLayout layout = LayoutFor(property);
        return layout.IsAtlas
            ? await TextureFactory.AttachAtlasTextureAsync(slot, vtf, textureName, role, layout)
            : await TextureFactory.AttachTextureAsync(slot, vtf, textureName, role);
    }

    /// <summary>
    /// Starts converting and saving the texture of <paramref name="property"/> in the background, with the same grid
    /// <see cref="AttachTextureAsync"/> uses, so that attaching it later only waits for the result.
    /// </summary>
    public Task<System.Uri> StartSaveAsync(string property, VtfFile vtf, string textureName, TextureRole role) =>
        TextureFactory.StartSaveAsync(vtf, textureName, role, LayoutFor(property));

    private void Plan(Vmt material)
    {
        string mainPrimary = null;
        string detailPrimary = null;

        foreach (KeyValuePair<string, float> entry in framerateByProperty)
        {
            string path = material.GetString(entry.Key);
            if (string.IsNullOrWhiteSpace(path) || !SledgeAssetCache.TryGetTextureByPath(path, out VtfFile vtf))
            {
                continue;
            }

            AtlasLayout layout = TextureFactory.GetAtlasLayout(vtf);
            if (!layout.IsAtlas)
            {
                continue;
            }

            bool detail = IsDetailProperty(entry.Key);
            ref string primary = ref (detail ? ref detailPrimary : ref mainPrimary);
            if (primary == null || (entry.Key == "$basetexture" && primary != "$basetexture"))
            {
                primary = entry.Key;
                if (detail)
                {
                    detailLayout = layout;
                    detailFramerate = entry.Value;
                }
                else
                {
                    mainLayout = layout;
                    mainFramerate = entry.Value;
                }
            }
            else if (SameFrameCount(material, primary, vtf) is false)
            {
                ModLog.Info($"AnimatedTexture: '{entry.Key}' has {vtf.GetFrameCount()} frames, but '{primary}' sets the grid " +
                            $"({(detail ? detailLayout : mainLayout).Frames} frames): the frames are resampled to match");
            }
        }
    }

    private static bool? SameFrameCount(Vmt material, string property, VtfFile other)
    {
        string path = material.GetString(property);
        return !string.IsNullOrWhiteSpace(path) && SledgeAssetCache.TryGetTextureByPath(path, out VtfFile vtf)
            ? vtf.GetFrameCount() == other.GetFrameCount()
            : null;
    }

    /// <summary>
    /// Creates the animation components. Returns whether the main and the detail offset are driven now, so
    /// that a TextureScroll proxy does not fight over the same field.
    /// </summary>
    public async Task<(bool Main, bool Detail)> ApplyAsync(Slot slot, Component material)
    {
        bool main = false;
        bool detail = false;
        MaterialTextureTransform transform = MaterialTextureTransform.For(material);

        foreach (bool isDetail in new[] { false, true })
        {
            AtlasLayout layout = isDetail ? detailLayout : mainLayout;
            if (!layout.IsAtlas)
            {
                continue;
            }

            if (isDetail ? !transform.SupportsDetail : !transform.SupportsMain)
            {
                ModLog.Info($"Texture animation skipped: {material.GetType().Name} has no " +
                            $"{(isDetail ? "detail " : string.Empty)}texture scale and offset");
                continue;
            }

            await default(ToWorld);
            try
            {
                CreateAnimation(
                    slot, layout, isDetail ? detailFramerate : mainFramerate,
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
                ModLog.Error($"Creating the {(isDetail ? "detail " : string.Empty)}texture animation failed: {ex.Message}");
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
