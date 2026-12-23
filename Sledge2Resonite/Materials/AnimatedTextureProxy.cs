using Elements.Core;
using FrooxEngine;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Importing;
using Sledge2Resonite.Textures;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
    private const string TargetFieldName = "Target";

    private readonly Dictionary<string, float> framerateByProperty = [];
    private AtlasLayout mainLayout = AtlasLayout.None;
    private AtlasLayout detailLayout = AtlasLayout.None;
    private bool useFrames;
    private readonly List<FrameSet> frameSets = [];
    private float mainFramerate = AnimatedTextureProxies.DefaultFramerate;
    private float detailFramerate = AnimatedTextureProxies.DefaultFramerate;

    /// <summary>
    /// Reads the animation proxies and plans the grid of each texture group from the textures that were loaded
    /// into <see cref="SledgeAssetCache"/>, so call it after they are loaded and before any texture is imported.
    /// </summary>
    /// <param name="isSurface">
    /// True for shaders that cover geometry, which may tile (lit materials, water, refract), false for sprites and
    /// particles (the unlit family). With the setting <c>animatedTextureMode</c> on auto, surfaces play their frames as
    /// separate textures and the others as a sprite sheet, see <see cref="AnimationModes"/>.
    /// </param>
    public static AnimatedTextureProxy Parse(Vmt material, bool isSurface = true)
    {
        var result = new AnimatedTextureProxy
        {
            useFrames = AnimationModes.UseFrames(ModSettings.AnimatedTextureMode, isSurface),
        };
        foreach (KeyValuePair<string, float> entry in AnimatedTextureProxies.ParseFramerates(material))
        {
            result.framerateByProperty[entry.Key] = entry.Value;
        }

        result.Plan(material);
        return result;
    }

    /// <summary>No animation at all.</summary>
    public static AnimatedTextureProxy None => new();

    /// <summary>Whether the texture of <paramref name="property"/> uses the detail scale and offset of the material.</summary>
    public static bool IsDetailProperty(string property) => property is "$detail" or "$normalmap2";

    public bool IsAnimated(string property) => framerateByProperty.ContainsKey(property);

    /// <summary>The grid of the main textures, <see cref="AtlasLayout.None"/> when they are not animated.</summary>
    /// <remarks>None when the frames are separate textures: maps built from other textures (emission, specular from
    /// an alpha channel) are then a single image of the first frame, not a sprite sheet.</remarks>
    public AtlasLayout MainLayout => useFrames ? AtlasLayout.None : mainLayout;

    /// <summary>
    /// The grid the texture of <paramref name="property"/> is imported with: the one of its group, or
    /// <see cref="AtlasLayout.None"/> when the group is not animated.
    /// </summary>
    public AtlasLayout LayoutFor(string property) => useFrames ? AtlasLayout.None : GroupLayout(property);

    private AtlasLayout GroupLayout(string property) => IsDetailProperty(property) ? detailLayout : mainLayout;

    /// <summary>
    /// Attaches the texture of <paramref name="property"/>, as a sprite sheet in the grid of its group when the
    /// group is animated and as a single image otherwise. Ends on the world thread.
    /// </summary>
    public async Task<StaticTexture2D> AttachTextureAsync(
        Slot slot, string property, VtfFile vtf, string textureName, TextureRole role)
    {
        AtlasLayout group = GroupLayout(property);
        if (useFrames && group.IsAtlas && vtf.GetFrameCount() > 1)
        {
            return await AttachFramesAsync(slot, property, vtf, textureName, role, group);
        }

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

    /// <summary>The textures of one animated map, one per step of the animation.</summary>
    private sealed record FrameSet(string Property, bool Detail, StaticTexture2D First, IReadOnlyList<StaticTexture2D> Textures);

    /// <summary>
    /// Imports every frame of the VTF as a texture of its own, on a child slot, and remembers them for
    /// <see cref="ApplyAsync"/>. Returns the first frame, which the converter assigns to its material field like any
    /// texture. A VTF with another frame count than the animation is spread over its steps (<see cref="AtlasLayout.FrameSources"/>).
    /// </summary>
    private async Task<StaticTexture2D> AttachFramesAsync(
        Slot slot, string property, VtfFile vtf, string textureName, TextureRole role, AtlasLayout group)
    {
        int[] sources = group.FrameSources(vtf.GetFrameCount());
        int[] distinct = sources.Distinct().ToArray();

        // All frames are converted and encoded at once, the textures are created when they are done.
        var saves = distinct.ToDictionary(frame => frame, frame => TextureFactory.StartFrameSaveAsync(vtf, textureName, role, frame));
        await Task.WhenAll(saves.Values);

        await default(ToWorld);
        Slot holder = slot.AddSlot("Frames " + property);
        var byFrame = new Dictionary<int, StaticTexture2D>();
        foreach (int frame in distinct)
        {
            StaticTexture2D texture = holder.AttachComponent<StaticTexture2D>();
            texture.URL.Value = saves[frame].Result;
            texture.IsNormalMap.Value = role.IsNormalMap();
            TextureFilterConfigurator.Apply(texture, vtf);
            byFrame[frame] = texture;
        }

        List<StaticTexture2D> steps = sources.Select(frame => byFrame[frame]).ToList();
        frameSets.Add(new FrameSet(property, IsDetailProperty(property), steps[0], steps));
        return steps[0];
    }

    private void Plan(Vmt material)
    {
        string mainPrimary = null;
        string detailPrimary = null;

        foreach (KeyValuePair<string, float> entry in framerateByProperty)
        {
            PlanProperty(material, entry, ref mainPrimary, ref detailPrimary);
        }
    }

    private void PlanProperty(Vmt material, KeyValuePair<string, float> entry, ref string mainPrimary, ref string detailPrimary)
    {
        string path = material.GetString(entry.Key);
        if (string.IsNullOrWhiteSpace(path) || !SledgeAssetCache.TryGetTextureByPath(path, out VtfFile vtf))
        {
            return;
        }

        AtlasLayout layout = TextureFactory.GetAtlasLayout(vtf);
        if (!layout.IsAtlas)
        {
            return;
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
        if (useFrames)
        {
            // Swapping textures leaves the scale and offset alone, so scroll and static transforms (tiling) still apply.
            await ApplyFramesAsync(slot, material);
            return (false, false);
        }

        MaterialTextureTransform transform = MaterialTextureTransform.For(material);
        bool main = await ApplyAtlasGroupAsync(slot, material, transform, false);
        bool detail = await ApplyAtlasGroupAsync(slot, material, transform, true);
        return (main, detail);
    }

    private async Task<bool> ApplyAtlasGroupAsync(
        Slot slot, Component material, MaterialTextureTransform transform, bool isDetail)
    {
        AtlasLayout layout = isDetail ? detailLayout : mainLayout;
        if (!layout.IsAtlas)
        {
            return false;
        }

        if (isDetail ? !transform.SupportsDetail : !transform.SupportsMain)
        {
            ModLog.Info($"Texture animation skipped: {material.GetType().Name} has no " +
                        $"{(isDetail ? "detail " : string.Empty)}texture scale and offset");
            return false;
        }

        await default(ToWorld);
        try
        {
            CreateAnimation(
                slot, layout, isDetail ? detailFramerate : mainFramerate,
                isDetail ? transform.DetailScale : transform.Scale,
                isDetail ? transform.DetailOffset : transform.Offset);
            return true;
        }
        catch (System.Exception ex)
        {
            ModLog.Error($"Creating the {(isDetail ? "detail " : string.Empty)}texture animation failed: {ex.Message}");
            return false;
        }
        finally
        {
            await default(ToBackground);
        }
    }

    private async Task ApplyFramesAsync(Slot slot, Component material)
    {
        if (frameSets.Count == 0)
        {
            return;
        }

        await default(ToWorld);
        foreach (FrameSet set in frameSets)
        {
            try
            {
                CreateFrameAnimation(slot, material, set, set.Detail ? detailFramerate : mainFramerate);
            }
            catch (System.Exception ex)
            {
                ModLog.Error($"Creating the frame animation of {set.Property} failed: {ex.Message}");
            }
        }

        await default(ToBackground);
    }

    private static void CreateFrameAnimation(Slot slot, Component material, FrameSet set, float framerate)
    {
        AssetRef<ITexture2D> target = FindTextureField(material, set.First);
        if (target == null)
        {
            ModLog.Info($"Texture animation skipped: no texture field of {material.GetType().Name} holds the first frame of {set.Property}");
            return;
        }

        // The multiplexer drives the texture field of the material with the texture at its index, the driver counts the index.
        var multiplexer = slot.AttachComponent<AssetMultiplexer<ITexture2D>>();
        var assets = (SyncAssetList<ITexture2D>)ComponentReflection.Get(multiplexer, "Assets");
        foreach (StaticTexture2D texture in set.Textures)
        {
            assets.Add(texture);
        }

        ComponentReflection.SetTarget(multiplexer, TargetFieldName, target);

        TimeIntDriver driver = slot.AttachComponent<TimeIntDriver>();
        ComponentReflection.SetValue(driver, "Scale", framerate);
        ComponentReflection.SetValue(driver, "Repeat", set.Textures.Count);
        ComponentReflection.SetTarget(driver, TargetFieldName, ComponentReflection.Get(multiplexer, "Index"));

        ModLog.Info($"AnimatedTexture: {set.Textures.Count} frame textures for {set.Property} at {framerate} fps");
    }

    /// <summary>The texture field of the material that currently holds <paramref name="texture"/>, null when there is none.</summary>
    private static AssetRef<ITexture2D> FindTextureField(Component material, StaticTexture2D texture)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (System.Type type = material.GetType(); type != null; type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(flags))
            {
                if (typeof(AssetRef<ITexture2D>).IsAssignableFrom(field.FieldType)
                    && field.GetValue(material) is AssetRef<ITexture2D> reference
                    && ReferenceEquals(reference.Target, texture))
                {
                    return reference;
                }
            }
        }

        return null;
    }

    private static void CreateAnimation(Slot slot, AtlasLayout layout, float framerate, IField<float2> scale, IField<float2> offset)
    {
        // The atlas lays the frames out in a grid, left to right and top to bottom, like AtlasInfo expects.
        // GridFrames (AtlasInfo.Frames) and the repeat of the driver are the real frame count, not columns * rows,
        // so the empty cells of the last row are never played.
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
        ComponentReflection.SetTarget(driver, TargetFieldName, ComponentReflection.Get(animator, "Frame"));

        ModLog.Info($"AnimatedTexture: {layout.Frames} frames ({layout.Columns}x{layout.Rows} grid, {layout.EmptyCells} empty cells) at {framerate} fps");
    }
}
