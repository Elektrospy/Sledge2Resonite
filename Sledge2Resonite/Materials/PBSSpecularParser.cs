using Elements.Assets;
using Elements.Core;
using FrooxEngine;
using Renderite.Shared;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Importing;
using Sledge2Resonite.Utilities;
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
/// "$basetexturetransform" &lt;matrix&gt; -> center .5 .5 scale 1 1 rotate 0 translate 0 0 -> TODO: get more details
/// --- Detail texture ---
/// "$detail" "some/path/texturename" -> Detail albedo texture
/// "$detailscale" "1" -> Detail albedo texture scale, default = 4 if not specified
/// "$detailtint" "[.5 .5 .5]" -> Detail texture color tint(RGB format)
/// "$detailblendfactor" "1" -> Lower values make the texture less visible. (0.0 - 1.0)
/// "$detailblendmode" "0" -> How to combine the detail material with the albedo.There are 12 different detail blend methods that can be used.
/// "$detailtexturetransform" &lt;matrix&gt; -> center .5 .5 scale 1 1 rotate 0 translate 0 0 -> TODO: get more details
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

// TODO: fails specular creation on securitystation_bits.vmt -> inside normalmap
public abstract class PBSSpecularParser
{
    private const int BytesPerPixel = 4;

    // TODO: the original set contained the malformed entry "$envmapmask, $ambientoccltexture"
    // (one string), which never matched anything. Specular masks are resolved separately in
    // ApplySpecularFromSpecularMapAsync, so it was left out to keep the behaviour unchanged.
    private static readonly HashSet<string> TextureProperties = new()
    {
        "$basetexture", "$detail", "$normalmap", "$bumpmap", "$heightmap", "$specmap_texture",
    };

    private static readonly char[] MultiValueDelimiters = { '{', '}', '[', ']' };

    private sealed record MaterialBuild(
        PBS_Specular Material,
        Slot Slot,
        Dictionary<string, string> Properties,
        Bitmap2D NormalMapBitmap);

    public virtual async Task<PBS_Specular> ParseMaterial(IEnumerable<KeyValuePair<string, string>> properties, string name)
    {
        await default(ToWorld);
        Slot slot = Engine.Current.WorldManager.FocusedWorld.AddSlot("Material: " + name);
        slot.PositionInFrontOfUser();
        PBS_Specular material = slot.CreateMaterialOrb<PBS_Specular>();
        await default(ToBackground);

        var propertyList = new List<KeyValuePair<string, string>>(properties);
        Bitmap2D normalMapBitmap = await AssignTexturesAsync(propertyList, slot, material);

        var build = new MaterialBuild(material, slot, ToDictionary(propertyList), normalMapBitmap);

        await ApplyAlphaClipAsync(build);
        await ApplyAlphaBlendAsync(build);
        await ApplySpecularFromSpecularMapAsync(build);
        await ApplySpecularFromAlbedoAlphaAsync(build);
        await ApplySpecularFromNormalMapAlphaAsync(build);
        await ApplyEmissionAsync(build);
        await ApplyAlbedoColorAsync(build);
        await ApplySpecularColorAsync(build);
        await ApplySpecularMapTintAsync(build);
        await ApplyDetailScaleAsync(build);
        await ApplyHeightMapScaleAsync(build);

        return material;
    }

    private static Dictionary<string, string> ToDictionary(List<KeyValuePair<string, string>> properties)
    {
        var dictionary = new Dictionary<string, string>();
        foreach (KeyValuePair<string, string> property in properties)
        {
            dictionary[property.Key] = property.Value;
        }

        return dictionary;
    }

    #region Texture assignment

    /// <summary>
    /// Creates a texture for every texture property and assigns it to the matching material slot.
    /// Returns the normal map bitmap (if any), which is needed later to extract a specular map.
    /// </summary>
    private static async Task<Bitmap2D> AssignTexturesAsync(
        List<KeyValuePair<string, string>> properties, Slot slot, PBS_Specular material)
    {
        Bitmap2D normalMapBitmap = null;

        foreach (KeyValuePair<string, string> property in properties)
        {
            if (!TextureProperties.Contains(property.Key))
            {
                continue;
            }

            if (!SledgeAssetCache.TryGetTextureByPath(property.Value, out VtfFile vtf))
            {
                LogMissingTexture(property.Value);
                continue;
            }

            // VTF contains mip-maps, but only the original (base) image is needed
            Bitmap2D bitmap = vtf.GetBaseImage().ToBitmap(ColorProfile.Linear);
            StaticTexture2D texture = await AttachSavedTextureAsync(slot, bitmap);
            TextureFilterConfigurator.Apply(texture, vtf);

            await default(ToWorld);
            switch (property.Key)
            {
                case "$basetexture":
                    material.AlbedoTexture.Target = texture;
                    break;
                case "$detail":
                    material.DetailAlbedoTexture.Target = texture;
                    break;
                case "$normalmap":
                case "$bumpmap":
                    material.NormalMap.Target = texture;
                    normalMapBitmap = bitmap;
                    await PrepareNormalMapAsync(texture, vtf, TexturePathResolver.GetTextureName(property.Value));
                    break;
                case "$heightmap":
                    material.HeightMap.Target = texture;
                    break;
            }

            await default(ToBackground);
        }

        return normalMapBitmap;
    }

    private static async Task PrepareNormalMapAsync(StaticTexture2D texture, VtfFile vtf, string textureName)
    {
        texture.IsNormalMap.Value = true;

        string lowerName = textureName.ToLower();
        bool isSSBump = vtf.HasImageFlag(VtfImageFlag.SsBump)
            && (lowerName.Contains("_bump") || lowerName.Contains("_ssbump"));
        if (isSSBump && ModSettings.AutoConvertSSBump)
        {
            await SSBumpConverter.ConvertToNormalMapAsync(texture);
        }

        // Source engine uses the DirectX convention for normal maps (Y- / top-down),
        // Resonite uses OpenGL (Y+ / bottom-up), so the green channel has to be inverted.
        if (ModSettings.InvertNormalMapGreen)
        {
            await texture.InvertG();
        }
    }

    private static void LogMissingTexture(string texturePath)
    {
        ModLog.Error($"Texture was not found in dictionary with name {TexturePathResolver.GetTextureName(texturePath)}");
        ModLog.Debug("Known textures: " + string.Join(", ", SledgeAssetCache.TextureNames));
    }

    /// <summary>
    /// Saves the bitmap to the local database and attaches a texture component for it. Ends on the world thread.
    /// </summary>
    private static async Task<StaticTexture2D> AttachSavedTextureAsync(Slot slot, Bitmap2D bitmap)
    {
        await default(ToWorld);
        StaticTexture2D texture = slot.AttachComponent<StaticTexture2D>();
        texture.URL.Value = await slot.World.Engine.LocalDB.SaveAssetAsync(bitmap);
        await default(ToWorld);
        return texture;
    }

    #endregion

    #region Blend mode

    private static async Task ApplyAlphaClipAsync(MaterialBuild build)
    {
        if (!IsEnabled(build.Properties, "$alphatest"))
        {
            return;
        }

        await WorldThread.RunAsync(() => build.Material.BlendMode.Value = BlendMode.Cutout);

        if (build.Properties.TryGetValue("$alphatestreference", out string cutoffText)
            && TryParseFloat(cutoffText, out float cutoff))
        {
            await WorldThread.RunAsync(() => build.Material.AlphaCutoff.Value = cutoff);
        }
    }

    private static async Task ApplyAlphaBlendAsync(MaterialBuild build)
    {
        if (build.Properties.TryGetValue("$translucent", out string translucent))
        {
            ModLog.Info("alphablend: " + translucent);
            if (translucent == "1")
            {
                await WorldThread.RunAsync(() => build.Material.BlendMode.Value = BlendMode.Alpha);
            }
        }
    }

    #endregion

    #region Specular

    /// <summary>
    /// "$envmapmask" / "$specmap_texture": merges the grayscale of the mask into the albedo alpha channel.
    /// </summary>
    private static async Task ApplySpecularFromSpecularMapAsync(MaterialBuild build)
    {
        if (!build.Properties.TryGetValue("$envmapmask", out string maskPath)
            && !build.Properties.TryGetValue("$specmap_texture", out maskPath))
        {
            return;
        }

        if (!build.Properties.TryGetValue("$basetexture", out string albedoPath))
        {
            return;
        }

        if (!SledgeAssetCache.TryGetTextureByPath(maskPath, out VtfFile maskVtf)
            || !SledgeAssetCache.TryGetTextureByPath(albedoPath, out VtfFile albedoVtf))
        {
            return;
        }

        await default(ToBackground);
        VtfImage albedoImage = albedoVtf.GetBaseImage();
        VtfImage maskImage = maskVtf.GetBaseImage();
        byte[] albedoData = albedoImage.GetBgra32Data();
        byte[] maskData = maskImage.GetBgra32Data();

        // BGRA layout: use the mask's average brightness as alpha, then take the colors from the albedo
        for (int i = 0; i < maskData.Length; i += BytesPerPixel)
        {
            maskData[i + 3] = (byte)((maskData[i] + maskData[i + 1] + maskData[i + 2]) / 3);

            maskData[i] = albedoData[i];
            maskData[i + 1] = albedoData[i + 1];
            maskData[i + 2] = albedoData[i + 2];
        }

        Bitmap2D specularMap = CreateSpecularByAlphaTransfer(
            BitmapFactory.CreateBgra32(albedoData, albedoImage.Width, albedoImage.Height, ColorProfile.Linear),
            BitmapFactory.CreateBgra32(maskData, maskImage.Width, maskImage.Height, ColorProfile.Linear));

        await AssignSpecularMapAsync(build, specularMap);
    }

    /// <summary>
    /// "$basealphaenvmapmask": the albedo contains the specular map in its alpha channel.
    /// </summary>
    private static async Task ApplySpecularFromAlbedoAlphaAsync(MaterialBuild build)
    {
        if (!IsEnabled(build.Properties, "$basealphaenvmapmask")
            || !build.Properties.TryGetValue("$basetexture", out string albedoPath)
            || !SledgeAssetCache.TryGetTextureByPath(albedoPath, out VtfFile albedoVtf))
        {
            return;
        }

        await default(ToBackground);
        Bitmap2D specularMap = albedoVtf.GetBaseImage().ToBitmap(ColorProfile.Linear, generateMipmaps: true);
        await AssignSpecularMapAsync(build, specularMap);
    }

    /// <summary>
    /// "$normalmapalphaenvmapmask": the normal map contains the specular map in its alpha channel.
    /// </summary>
    private static async Task ApplySpecularFromNormalMapAlphaAsync(MaterialBuild build)
    {
        if (build.NormalMapBitmap == null
            || !IsEnabled(build.Properties, "$normalmapalphaenvmapmask")
            || !build.Properties.TryGetValue("$basetexture", out string albedoPath))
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
        Bitmap2D albedo = albedoVtf.GetBaseImage().ToBitmap(ColorProfile.Linear);
        Bitmap2D specularMap = CreateSpecularByAlphaTransfer(albedo, build.NormalMapBitmap);
        await AssignSpecularMapAsync(build, specularMap);
    }

    private static async Task AssignSpecularMapAsync(MaterialBuild build, Bitmap2D specularMap)
    {
        StaticTexture2D texture = await AttachSavedTextureAsync(build.Slot, specularMap);
        build.Material.SpecularMap.Target = texture;
        await default(ToBackground);
    }

    private static async Task ApplySpecularColorAsync(MaterialBuild build)
    {
        if (!build.Properties.TryGetValue("$envmaptint", out string tintText))
        {
            return;
        }

        ModLog.Info("Specular color tint: " + tintText);
        if (ValveVectorParser.TryParseFloat3(tintText, out float3 tint))
        {
            await WorldThread.RunAsync(() => build.Material.SpecularColor.Value = ToColorX(tint));
        }
        else
        {
            ModLog.Error("Failed to parse float3 with " + tintText);
        }
    }

    // TODO: unfinished feature. The original code resolved a tint but never applied it to the
    // specular map (and crashed on one of its branches), so for now this only reports the request.
    private static Task ApplySpecularMapTintAsync(MaterialBuild build)
    {
        if (ModSettings.TintSpecular)
        {
            ModLog.Info("Tinting the specular map is not implemented yet");
        }

        return Task.CompletedTask;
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
        if (!IsEnabled(build.Properties, "$selfillum")
            || !build.Properties.TryGetValue("$basetexture", out string albedoPath)
            || !SledgeAssetCache.TryGetTextureByPath(albedoPath, out VtfFile albedoVtf))
        {
            return;
        }

        await default(ToBackground);
        Bitmap2D emissionBitmap = albedoVtf.GetBaseImage().ToBitmap(ColorProfile.Linear);

        StaticTexture2D texture = await AttachSavedTextureAsync(build.Slot, emissionBitmap);
        build.Material.EmissiveMap.Target = texture;

        // Blend the texture over black so only the emissive parts remain
        await texture.ProcessPixels(pixel => color.AlphaBlend(pixel, color.Black));
        await default(ToBackground);

        await ApplyEmissionColorAsync(build);
    }

    private static async Task ApplyEmissionColorAsync(MaterialBuild build)
    {
        if (!build.Properties.TryGetValue("$selfillumtint", out string tintText))
        {
            await WorldThread.RunAsync(() => build.Material.EmissiveColor.Value = colorX.White);
            return;
        }

        ModLog.Info("emission color tint: " + tintText);
        if (ValveVectorParser.TryParseFloat3(tintText, out float3 tint))
        {
            await WorldThread.RunAsync(() => build.Material.EmissiveColor.Value = ToColorX(tint));
        }
        else
        {
            ModLog.Error("Failed to parse float3 with " + tintText);
        }
    }

    #endregion

    #region Colors and scales

    private static async Task ApplyAlbedoColorAsync(MaterialBuild build)
    {
        if (build.Properties.TryGetValue("$color", out string colorText)
            && ValveVectorParser.TryParseFloat3(colorText, out float3 albedoColor))
        {
            await WorldThread.RunAsync(() => build.Material.AlbedoColor.Value = ToColorX(albedoColor));
        }
    }

    private static async Task ApplyDetailScaleAsync(MaterialBuild build)
    {
        if (!build.Properties.TryGetValue("$detailscale", out string scaleText))
        {
            return;
        }

        await default(ToWorld);

        if (scaleText.IndexOfAny(MultiValueDelimiters) >= 0)
        {
            if (ValveVectorParser.TryParseFloat2(scaleText, out float2 scale))
            {
                build.Material.DetailTextureScale.Value = scale;
            }
        }
        else if (TryParseFloat(scaleText, out float uniformScale))
        {
            build.Material.DetailTextureScale.Value = new float2(uniformScale, uniformScale);
        }
        else
        {
            ModLog.Error("Failed to parse value with " + scaleText);
        }

        await default(ToBackground);
    }

    private static async Task ApplyHeightMapScaleAsync(MaterialBuild build)
    {
        if (build.Properties.TryGetValue("$pomscale", out string scaleText)
            && TryParseFloat(scaleText, out float scale))
        {
            await WorldThread.RunAsync(() => build.Material.HeightScale.Value = scale);
        }
    }

    #endregion

    #region Helpers

    private static bool IsEnabled(Dictionary<string, string> properties, string key) =>
        properties.TryGetValue(key, out string value) && value == "1";

    private static bool TryParseFloat(string text, out float value) =>
        float.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value);

    private static colorX ToColorX(float3 rgb) => new(new float4(rgb.x, rgb.y, rgb.z, 1));

    #endregion
}
