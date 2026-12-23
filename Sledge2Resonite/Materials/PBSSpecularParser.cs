using Elements.Assets;
using Elements.Core;
using FrooxEngine;
using Renderite.Shared;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Importing;
using Sledge2Resonite.Textures;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Abstract class providing the base functionality for converting source materials into neos equivalents
/// </summary>
/// <remarks>
///  --- Albedo texture ---
/// "$basetexture" "some/path/texturename" -> Albedo texture
/// "$color" "[1 1 1]" -> Albedo color tint(RGB format)
/// "$basetexturetransform" &lt;matrix&gt; -> center .5 .5 scale 1 1 rotate 0 translate 0 0
/// --- Detail texture ---
/// "$detail" "some/path/texturename" -> Detail albedo texture
/// "$detailscale" "1" -> Detail albedo texture scale, default = 4 if not specified
/// "$detailtint" "[.5 .5 .5]" -> Detail texture color tint(RGB format)
/// "$detailblendfactor" "1" -> Lower values make the texture less visible. (0.0 - 1.0); read by DetailBlend, the detail slot has no strength, so it is only logged
/// "$detailblendmode" "0" -> How to combine the detail material with the albedo. 12 modes; only 0 (and 7 approximated) fit the detail slot, see DetailBlend
/// "$detailtexturetransform" &lt;matrix&gt; -> center .5 .5 scale 1 1 rotate 0 translate 0 0
/// --- Normal map ---
/// "$normalmap" "some/path/texturename" -> Normal map texture
/// "$bumpmap" "some/path/texturename" -> Same as normal map texture
/// "$AmbientOcclTexture" "some/path/texturename" -> Ambient occlusion texture
/// "$AmbientOcclColor" "[.4 .4 .4]" -> Ambient occlusion color tint (RGB format)
/// "$AmbientOcclusion" "1" -> Controls strength of Ambient Occlusion. (1 = fully enabled, 0 = fully disabled)
/// --- Height map ---
/// "$heightmap" "some/path/texturename" -> Height map texture
/// "$POMSCALE" ".01" -> Height map scale
/// --- Specular map ---
/// "$envmapmask" "some/path/texturename" -> Specular texture
/// "$envmaptint" "[1 1 1]" -> Specular color tint(RGB format)
/// "$envmapcontrast" "1" -> Controls the contrast of the reflection. 0 is natural contrast, while 1 is the full squaring of the color (i.e.color* color)
/// "$envmapsaturation" "[1 1 1]" -> Controls the color saturation of the reflection. 0 is greyscale, while 1 is natural saturation.
/// "$basealphaenvmapmask" "1" -> Albedo contains specular map in alpha channel, Alpha channels embedded in $basetexture work in reverse.
/// "$normalmapalphaenvmapmask" "1" -> The normal map contains a specular map in its alpha channel
/// "$normalalphaenvmapmask" "1" -> common typo of the same setting
/// "$envmapmaskintintmasktexture" "1" -> Use the red channel of the $tintmasktexture as the specular mask.
/// "$specmap_texture" "some/path/texturename" -> Specular texture, used with special shader for Black Mesa (Blue Shift)
/// "$specmap_mode" "1" -> Defines style and behaviour for speculars. 0: ignore $specmap_texture, 1: use as glossiness map, 2: use as tint map
/// --- Emission ---
/// "$selfillum" "1" -> Material is emissive, use albedo texture with blacked out background if "$selfillummask" is not set
/// "$selfillum_envmapmask_alpha" "1" -> replaces the original "$selfillum" command
/// "$selfillumtexture" "some/path/texturename" -> Emission texture
/// "$selfillummask" "some/path/texturename" -> Emission texture
/// "$selfillumtint" "[1 1 1]" -> Emission color tint (RGB format)
/// "$selfillummaskscale" "1" -> Scales the self-illumination effect strength.Default value is 1.0
/// --- Alpha ---
/// "$alpha" "1" -> It scales the opacity of an entire material by the given value. 1 is entirely opaque, 0 is invisible.
/// "$alphatest" "1" -> Alpha clip enable/disable, (bool, 0 / 1)
/// "$alphatestreference" ".5" -> Alpha clip cutoff value, (float, 0 - 1)
/// "$translucent" "1" -> It specifies that the material should be partially see-through. (bool)
/// --- Culling ---
/// "$nocull" "1" ->  It disables backface culling, resulting in triangles showing from both sides.
/// --- Color ---
/// There are two ways of expressing a color tint value
/// "[ &lt;float&gt; &lt;float&gt; &lt;float&gt; ]"    -> going from 0 to 1
/// "{ &lt;int&gt; &lt;int&gt; &lt;int&gt; }"          -> going 0 to 255
/// --- Regrets ---
/// using regions :(
/// </remarks>
/// <see href="https://developer.valvesoftware.com/wiki/Category:List_of_Shader_Parameters"/>

internal abstract class PbsSpecularParser : SourceMaterialConverter
{
    private const string BaseTextureKey = "$basetexture";

    private const int BytesPerPixel = 4;

    private sealed record MaterialBuild(
        PbsTarget Material,
        Slot Slot,
        PbsSettings Settings,
        VtfFile NormalMapVtf,
        AnimatedTextureProxy Animation);

    /// <summary>
    /// Decides how the material uses alpha. Shaders that treat the alpha channels differently override this,
    /// the conversion below only follows the result.
    /// </summary>
    protected virtual AlphaUsage ResolveAlphaUsage(Vmt material) => AlphaUsage.FromEnvmapMaskRules(material);

    /// <summary>
    /// Decides the specular color of the material. Shaders with phong lighting override this.
    /// </summary>
    protected virtual SpecularSettings ResolveSpecularSettings(Vmt material) => SpecularSettings.FromEnvmapRules(material);

    protected override async Task ConvertCoreAsync(Vmt material, string materialName, IImportProgress progress, IMaterialDestination destination)
    {
        PbsSettings settings = PbsSettings.FromVmt(material, ResolveAlphaUsage(material), ResolveSpecularSettings(material));

        await default(ToWorld);
        Slot slot = MaterialSlot.Open(materialName, progress, destination);
        bool dualSided = settings.ChooseDualSided(ModSettings.DoubleSidedMaterials);
        PbsTarget pbsMaterial = PbsTarget.Create(slot, dualSided, createOrb: destination == null);
        if (dualSided)
        {
            ModLog.Info("$nocull: using the double sided PBS specular material (alpha clipped, or setting doubleSidedMaterials)");
        }
        else if (settings.DoubleSided)
        {
            ModLog.Info("$nocull: the material stays single sided (it has detail or height maps, or it is not alpha clipped and setting doubleSidedMaterials is off)");
        }
        await progress.AttachAsync(slot);
        await default(ToBackground);

        AnimatedTextureProxy animated = AnimatedTextureProxy.Parse(material);
        VtfFile normalMapVtf = await AssignTexturesAsync(settings, slot, pbsMaterial, animated, progress);

        var build = new MaterialBuild(pbsMaterial, slot, settings, normalMapVtf, animated);

        progress.Report(ImportPhases.Maps.Start, "Alpha, specular and emission");
        await ApplyAlphaClipAsync(build);
        await ApplyAlphaBlendAsync(build);
        await ApplySpecularFromSpecularMapAsync(build);
        await ApplySpecularFromAlbedoAlphaAsync(build);
        await ApplySpecularFromNormalMapAlphaAsync(build);
        await ApplyEmissionAsync(build);
        await ApplyAlbedoColorAsync(build);
        await ApplySpecularColorAsync(build);
        LogDetailPlan(settings.Detail);
        await ApplyDetailScaleAsync(build);
        await ApplyHeightMapScaleAsync(build);

        progress.Report(ImportPhases.Finish.Start, "Animation and scrolling");
        await TextureProxies.ApplyAsync(build.Slot, material, build.Material.Component, animated);
    }

    #region Texture assignment

    /// <summary>
    /// Creates a texture for every texture property and assigns it to the matching material slot.
    /// Returns the VTF of the normal map (if any), which is needed later to extract a specular map.
    /// </summary>
    private static async Task<VtfFile> AssignTexturesAsync(
        PbsSettings settings,
        Slot slot,
        PbsTarget material,
        AnimatedTextureProxy animated,
        IImportProgress progress)
    {
        VtfFile normalMapVtf = null;
        bool vmtMarksSsBump = settings.SsBump;

        // Converting a texture and encoding it is the slowest part of an import. All textures of the material are
        // started at once, so they are converted and saved in parallel, and the loop below only waits for each result.
        StartTextureSaves(settings, animated, vmtMarksSsBump);

        int done = 0;
        foreach (KeyValuePair<string, string> property in settings.Textures)
        {
            if (!SledgeAssetCache.TryGetTextureByPath(property.Value, out VtfFile vtf))
            {
                LogMissingTexture(property.Value);
                continue;
            }

            progress.Report(ImportPhases.Textures.Step(done++, settings.Textures.Count),
                "Texture " + TexturePathResolver.GetTextureName(property.Value));

            string textureName = TexturePathResolver.GetTextureName(property.Value);
            TextureRole role = GetTextureRole(property.Key, textureName, vtf, vmtMarksSsBump);
            StaticTexture2D texture = await animated.AttachTextureAsync(
                slot, property.Key, vtf, TexturePathResolver.GetTextureKey(property.Value), role);

            await default(ToWorld);
            switch (property.Key)
            {
                case BaseTextureKey:
                    material.AlbedoTexture.Target = texture;
                    break;
                case "$detail":
                    LogUnsupportedWithoutDetail(material, property.Key);
                    if (material.Lit is { } litDetailAlbedoTexture)
                    {
                        litDetailAlbedoTexture.DetailAlbedoTexture.Target = texture;
                    }
                    break;
                case "$normalmap":
                case "$bumpmap":
                    material.NormalMap.Target = texture;
                    normalMapVtf = vtf;
                    break;
                case "$normalmap2":
                    LogUnsupportedWithoutDetail(material, property.Key);
                    if (material.Lit is { } litDetailNormalMap)
                    {
                        litDetailNormalMap.DetailNormalMap.Target = texture;
                    }
                    break;
                case "$heightmap":
                    LogUnsupportedWithoutDetail(material, property.Key);
                    if (material.Lit is { } litHeightMap)
                    {
                        litHeightMap.HeightMap.Target = texture;
                    }
                    break;
            }

            await default(ToBackground);
        }

        return normalMapVtf;
    }

    /// <summary>
    /// Starts the conversion and save of every texture the material needs, including the emission map that is made
    /// from the base texture, with the same arguments the assignment below uses, so they share the cached tasks.
    /// </summary>
    private static void StartTextureSaves(PbsSettings settings, AnimatedTextureProxy animated, bool vmtMarksSsBump)
    {
        foreach (KeyValuePair<string, string> property in settings.Textures)
        {
            if (SledgeAssetCache.TryGetTextureByPath(property.Value, out VtfFile vtf))
            {
                TextureRole role = GetTextureRole(
                    property.Key, TexturePathResolver.GetTextureName(property.Value), vtf, vmtMarksSsBump);
                _ = animated.StartSaveAsync(property.Key, vtf, TexturePathResolver.GetTextureKey(property.Value), role);
            }
        }

        string albedoPath = settings.BaseTexture;
        if (settings.Emission && albedoPath != null && SledgeAssetCache.TryGetTextureByPath(albedoPath, out VtfFile albedoVtf))
        {
            _ = animated.StartSaveAsync(
                BaseTextureKey, albedoVtf, TexturePathResolver.GetTextureKey(albedoPath), TextureRole.Emission);
        }
    }

    private static TextureRole GetTextureRole(string propertyKey, string textureName, VtfFile vtf, bool vmtMarksSsBump) =>
        propertyKey switch
        {
            BaseTextureKey => TextureRole.Albedo,
            "$detail" => TextureRole.Detail,
            "$normalmap" or "$bumpmap" or "$normalmap2" => TextureRoleResolver.ForNormalMap(textureName, vtf, vmtMarksSsBump),
            "$heightmap" => TextureRole.Height,
            _ => TextureRole.Specular,
        };

    /// <summary>Cannot happen with the current choice of material (see <see cref="PbsSettings.UseDualSided"/>), kept as a guard.</summary>
    private static void LogUnsupportedWithoutDetail(PbsTarget material, string key)
    {
        if (material.Lit == null)
        {
            ModLog.Info($"{key} is not used: the double sided material has no slot for it");
        }
    }

    private static void LogMissingTexture(string texturePath)
    {
        // Not an error of the mod, the content search already logged where it looked. The material is imported without it.
        ModLog.Info($"Texture {TexturePathResolver.GetTextureName(texturePath)} is not available, the material is imported without it");
        ModLog.Debug("Known textures: " + string.Join(", ", SledgeAssetCache.TextureNames));
    }

    #endregion

    #region Blend mode

    private static async Task ApplyAlphaClipAsync(MaterialBuild build)
    {
        if (!build.Settings.Alpha.AlphaTest)
        {
            return;
        }

        await WorldThread.RunAsync(() => build.Material.SetCutout());

        if (build.Settings.Alpha.AlphaTestReference is float cutoff)
        {
            await WorldThread.RunAsync(() => build.Material.SetAlphaCutoff(cutoff));
        }
    }

    private static async Task ApplyAlphaBlendAsync(MaterialBuild build)
    {
        if (build.Settings.Alpha.Translucent)
        {
            ModLog.Info("alphablend: translucent");
            await WorldThread.RunAsync(() => build.Material.SetAlphaBlend());
        }
    }

    #endregion

    #region Specular

    /// <summary>
    /// "$envmapmask" / "$specmap_texture": merges the grayscale of the mask into the albedo alpha channel.
    /// The albedo colors are converted to linear, as the specular map is sampled as linear data.
    /// </summary>
    private static async Task ApplySpecularFromSpecularMapAsync(MaterialBuild build)
    {
        string maskPath = build.Settings.SpecularMask;
        string albedoPath = build.Settings.BaseTexture;
        if (maskPath == null || albedoPath == null)
        {
            return;
        }

        if (!SledgeAssetCache.TryGetTextureByPath(maskPath, out VtfFile maskVtf)
            || !SledgeAssetCache.TryGetTextureByPath(albedoPath, out VtfFile albedoVtf))
        {
            return;
        }

        await default(ToBackground);
        // Both maps share the material's grid: with an animated base texture the specular map must be a sprite
        // sheet too, or it would show the wrong part while playing. All pixel arrays are copies, they end up
        // inside bitmaps that are edited below and the VTFs stay untouched.
        AtlasLayout layout = build.Animation.MainLayout;
        byte[] albedoData = TextureFactory.GetPixels(albedoVtf, TextureRole.SpecularFromAlbedo, layout, out int albedoWidth, out int albedoHeight);
        byte[] maskData = TextureFactory.GetPixels(maskVtf, TextureRole.Mask, layout, out int maskWidth, out int maskHeight);

        // BGRA layout: the mask's average brightness becomes its alpha. Only that alpha is used, the colors
        // come from the albedo, which does not need to have the size of the mask.
        for (int i = 0; i + 3 < maskData.Length; i += BytesPerPixel)
        {
            maskData[i + 3] = (byte)((maskData[i] + maskData[i + 1] + maskData[i + 2]) / 3);
        }

        Bitmap2D specularMap = CreateSpecularByAlphaTransfer(
            BitmapFactory.CreateBgra32(albedoData, albedoWidth, albedoHeight, ColorProfile.Linear),
            BitmapFactory.CreateBgra32(maskData, maskWidth, maskHeight, ColorProfile.Linear));

        await AssignSpecularMapAsync(build, specularMap);
    }

    /// <summary>
    /// The albedo contains the specular map in its alpha channel (see <see cref="AlphaUsage.BaseAlphaIsSpecularMask"/>).
    /// </summary>
    private static async Task ApplySpecularFromAlbedoAlphaAsync(MaterialBuild build)
    {
        string albedoPath = build.Settings.BaseTexture;
        if (!build.Settings.Alpha.BaseAlphaIsSpecularMask
            || albedoPath == null
            || !SledgeAssetCache.TryGetTextureByPath(albedoPath, out VtfFile albedoVtf))
        {
            return;
        }

        await default(ToBackground);

        if (build.Animation.MainLayout.IsAtlas)
        {
            // The albedo is an animated sprite sheet and the material has one scale and offset for all its
            // maps, so this map needs the same sheet or it would show the wrong part while playing.
            StaticTexture2D atlasTexture = await AttachBaseDerivedTextureAsync(
                build, albedoVtf, albedoPath, TextureRole.SpecularFromAlbedo);
            await WorldThread.RunAsync(() => build.Material.SpecularMap.Target = atlasTexture);
            return;
        }

        Bitmap2D specularMap = TextureFactory.CreateBitmap(albedoVtf, TextureRole.SpecularFromAlbedo);
        await AssignSpecularMapAsync(build, specularMap);
    }

    /// <summary>
    /// The normal map contains the specular map in its alpha channel (see <see cref="AlphaUsage.NormalAlphaIsSpecularMask"/>).
    /// </summary>
    private static async Task ApplySpecularFromNormalMapAlphaAsync(MaterialBuild build)
    {
        string albedoPath = build.Settings.BaseTexture;
        if (build.NormalMapVtf == null
            || !build.Settings.Alpha.NormalAlphaIsSpecularMask
            || albedoPath == null)
        {
            return;
        }

        ModLog.Info("got specular in normalmap alpha channel");
        if (!SledgeAssetCache.TryGetTextureByPath(albedoPath, out VtfFile albedoVtf))
        {
            ModLog.Error($"Couldn't find albedo texture: {TexturePathResolver.GetTextureName(albedoPath)}");
            return;
        }

        await default(ToBackground);

        // Only the alpha channel of the normal map is used, so it is read as plain data. Both maps are read in the
        // grid of the material: an animated material plays one grid on all its maps, so the specular map must be a
        // sprite sheet of the same frames too, even if the normal map has another number of frames.
        AtlasLayout layout = build.Animation.MainLayout;
        Bitmap2D normalMapAlpha = TextureFactory.CreateBitmapForLayout(build.NormalMapVtf, TextureRole.Mask, layout);
        if (!normalMapAlpha.HasTransparentPixels())
        {
            // A mask that is opaque everywhere selects everything, so the material needs no specular map.
            ModLog.Debug("The alpha channel of the normal map is fully opaque, no specular map needed");
            return;
        }

        Bitmap2D albedo = TextureFactory.CreateBitmapForLayout(albedoVtf, TextureRole.SpecularFromAlbedo, layout);
        Bitmap2D specularMap = CreateSpecularByAlphaTransfer(albedo, normalMapAlpha);
        await AssignSpecularMapAsync(build, specularMap);
    }

    private static async Task AssignSpecularMapAsync(MaterialBuild build, Bitmap2D specularMap)
    {
        TintSpecularMap(build, specularMap);
        StaticTexture2D texture = await TextureFactory.AttachBitmapAsync(build.Slot, specularMap);
        await WorldThread.RunAsync(() => build.Material.SpecularMap.Target = texture);
    }

    private static async Task ApplySpecularColorAsync(MaterialBuild build)
    {
        if (build.Settings.Specular.Tint is not { } tint)
        {
            return;
        }

        ModLog.Info($"Specular color tint: {tint.R} {tint.G} {tint.B}");
        await WorldThread.RunAsync(() => build.Material.SpecularColor.Value = ToColorX(new float3(tint.R, tint.G, tint.B)));
    }

    /// <summary>
    /// The setting "tintSpecular": multiplies the color channels of a specular map made here (from the alpha of the albedo or
    /// the normal map, or from a mask) with the "$color" of the material, as the setting says. Maps taken over unchanged
    /// (an atlas made by <see cref="AttachBaseDerivedTextureAsync"/>) are not tinted. Only plain BGRA32 data is touched.
    /// </summary>
    private static void TintSpecularMap(MaterialBuild build, Bitmap2D specularMap)
    {
        if (!ModSettings.TintSpecular || build.Settings.AlbedoColor is not { Length: >= 3 } color)
        {
            return;
        }

        if (specularMap.Format != TextureFormat.BGRA32 || specularMap.RawData.Length == 0)
        {
            ModLog.Info("The specular map is not 8 bit BGRA data, it is not tinted");
            return;
        }

        BgraPixelOps.MultiplyColor(specularMap.RawData, color[0], color[1], color[2]);
    }

    /// <summary>
    /// Copies the alpha channel of <paramref name="donor"/> into <paramref name="albedo"/>.
    /// </summary>
    private static Bitmap2D CreateSpecularByAlphaTransfer(Bitmap2D albedo, Bitmap2D donor)
    {
        if (!donor.HasTransparentPixels())
        {
            return albedo;
        }

        if (albedo.Size != donor.Size)
        {
            donor = donor.GetRescaled(albedo.Size, false, false, Filtering.Lanczos3);
        }

        // The atlas of an animated material is millions of pixels, so copy the alpha bytes directly when both
        // bitmaps are plain BGRA32 data, and fall back to reading pixel by pixel otherwise.
        if (albedo.Format == TextureFormat.BGRA32 && donor.Format == TextureFormat.BGRA32
            && albedo.RawData.Length > 0 && albedo.RawData.Length == donor.RawData.Length)
        {
            Span<byte> target = albedo.RawData;
            ReadOnlySpan<byte> source = donor.RawData;
            for (int i = 3; i < target.Length; i += BytesPerPixel)
            {
                target[i] = source[i];
            }

            return albedo;
        }

        for (int x = 0; x < albedo.Size.x; x++)
        {
            for (int y = 0; y < albedo.Size.y; y++)
            {
                color albedoPixel = albedo.GetPixel(x, y);
                color donorPixel = donor.GetPixel(x, y);
                albedo.SetPixel(x, y, new color(albedoPixel.r, albedoPixel.g, albedoPixel.b, donorPixel.a));
            }
        }

        return albedo;
    }

    #endregion

    #region Emission

    private static async Task ApplyEmissionAsync(MaterialBuild build)
    {
        string albedoPath = build.Settings.BaseTexture;
        if (!build.Settings.Emission
            || albedoPath == null
            || !SledgeAssetCache.TryGetTextureByPath(albedoPath, out VtfFile albedoVtf))
        {
            return;
        }

        await default(ToBackground);

        // The role blends the texture over black while it is decoded, so only the emissive parts remain.
        // When the albedo is an animated sprite sheet the emission map is the same sheet, so both stay in step.
        StaticTexture2D texture = await AttachBaseDerivedTextureAsync(build, albedoVtf, albedoPath, TextureRole.Emission);
        await WorldThread.RunAsync(() => build.Material.EmissiveMap.Target = texture);

        await ApplyEmissionColorAsync(build);
    }

    /// <summary>
    /// Attaches a texture made from the base texture. If the base texture was imported as an animated sprite sheet
    /// the new texture is the same sheet, otherwise a single image.
    /// </summary>
    private static Task<StaticTexture2D> AttachBaseDerivedTextureAsync(
        MaterialBuild build, VtfFile albedoVtf, string albedoPath, TextureRole role)
    {
        string key = TexturePathResolver.GetTextureKey(albedoPath);
        return build.Animation.AttachTextureAsync(build.Slot, BaseTextureKey, albedoVtf, key, role);
    }

    private static async Task ApplyEmissionColorAsync(MaterialBuild build)
    {
        float[] tint = build.Settings.EmissionTint;
        if (tint == null)
        {
            // Missing, or a value that cannot be read: an untinted glow is the useful fallback.
            await WorldThread.RunAsync(() => build.Material.EmissiveColor.Value = colorX.White);
            return;
        }

        ModLog.Info($"emission color tint: {tint[0]} {tint[1]} {tint[2]}");
        await WorldThread.RunAsync(() => build.Material.EmissiveColor.Value = ToColorX(tint));
    }

    #endregion

    #region Colors and scales

    private static async Task ApplyAlbedoColorAsync(MaterialBuild build)
    {
        if (build.Settings.AlbedoColor is { } rgb)
        {
            await WorldThread.RunAsync(() => build.Material.AlbedoColor.Value = ToColorX(rgb));
        }
    }

    private static void LogDetailPlan(DetailPlan detail)
    {
        if (detail == null)
        {
            return;
        }

        foreach (string note in detail.Notes)
        {
            ModLog.Info(note);
        }
    }

    private static async Task ApplyDetailScaleAsync(MaterialBuild build)
    {
        if (build.Settings.DetailScale is not { } scale || build.Material.Lit is not { } lit)
        {
            return;
        }

        await WorldThread.RunAsync(() => lit.DetailTextureScale.Value = new float2(scale[0], scale[1]));
    }

    private static async Task ApplyHeightMapScaleAsync(MaterialBuild build)
    {
        if (build.Settings.HeightScale is float scale && build.Material.Lit is { } lit)
        {
            await WorldThread.RunAsync(() => lit.HeightScale.Value = scale);
        }
    }

    #endregion

    #region Helpers

    private static colorX ToColorX(float3 rgb) => new(new float4(rgb.x, rgb.y, rgb.z, 1));

    private static colorX ToColorX(float[] rgb) => ToColorX(new float3(rgb[0], rgb[1], rgb[2]));

    #endregion
}
