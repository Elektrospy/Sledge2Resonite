using Elements.Assets;
using Elements.Core;
using FrooxEngine;
using Renderite.Shared;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Importing;
using Sledge2Resonite.Utilities;
using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Sledge2Resonite.Textures;

/// <summary>
/// Turns VTF textures into Resonite assets according to their <see cref="TextureRole"/>.
/// </summary>
internal static class TextureFactory
{
    public static ColorProfile GetColorProfile(TextureRole role) =>
        role.IsColorData() ? ColorProfile.sRGB : ColorProfile.Linear;

    /// <summary>
    /// Applies the conversions a role needs to BGRA32 pixel data, in place:
    /// an SSBump becomes a normal map first, then normal maps get their green channel inverted,
    /// emission is blended over black and an albedo used as specular color is converted to linear.
    /// </summary>
    public static void ApplyRoleProcessing(byte[] bgra, TextureRole role)
    {
        if (role == TextureRole.SsBump)
        {
            BgraPixelOps.ConvertSsBumpToNormal(bgra);
        }

        if (role.IsNormalMap() && ModSettings.InvertNormalMapGreen)
        {
            BgraPixelOps.InvertGreen(bgra);
        }

        if (role == TextureRole.Emission)
        {
            BgraPixelOps.BlendOverBlack(bgra);
        }

        if (role == TextureRole.SpecularFromAlbedo)
        {
            BgraPixelOps.ConvertSrgbToLinear(bgra);
        }
    }

    /// <summary>
    /// Creates a bitmap from the full resolution image of a VTF. The pixel data is copied before it is
    /// converted, so the VTF stays untouched and can be used again for another role.
    /// </summary>
    public static Bitmap2D CreateBitmap(
        VtfFile vtf, TextureRole role, bool generateMipmaps = false, string originalFormat = null)
    {
        VtfImage image = vtf.GetBaseImage();
        byte[] pixels = (byte[])image.GetBgra32Data().Clone();
        ApplyRoleProcessing(pixels, role);

        return BitmapFactory.CreateBgra32(pixels, image.Width, image.Height, GetColorProfile(role), generateMipmaps, originalFormat);
    }

    /// <summary>
    /// The BGRA pixels of a texture in the grid of <paramref name="layout"/>, or of its base image when the layout is
    /// no atlas. The role's conversion is applied to a copy.
    /// </summary>
    public static byte[] GetPixels(VtfFile vtf, TextureRole role, AtlasLayout layout, out int width, out int height)
    {
        if (layout.IsAtlas)
        {
            return VtfTextureImporter.CreateAtlasPixels(vtf, role, layout, out width, out height);
        }

        VtfImage image = vtf.GetBaseImage();
        width = image.Width;
        height = image.Height;
        byte[] pixels = (byte[])image.GetBgra32Data().Clone();
        ApplyRoleProcessing(pixels, role);
        return pixels;
    }

    /// <summary>Like <see cref="CreateBitmap"/>, but in the grid of <paramref name="layout"/> (see <see cref="GetPixels"/>).</summary>
    public static Bitmap2D CreateBitmapForLayout(
        VtfFile vtf, TextureRole role, AtlasLayout layout, bool generateMipmaps = false)
    {
        byte[] pixels = GetPixels(vtf, role, layout, out int width, out int height);
        return BitmapFactory.CreateBgra32(
            pixels, width, height, GetColorProfile(role), generateMipmaps, layout.IsAtlas ? "VTF_Atlas" : null);
    }

    /// <summary>
    /// Starts converting and saving a texture to the local database, and returns the task of the save. The result is
    /// cached for the rest of the import: a texture that is requested again, or that two materials share, is converted
    /// and saved once, and starting the same save twice returns the same task. Nothing waits for it here, so
    /// converters start the saves of all their textures first and await them one after another. That way the
    /// conversion and the (slow) encoding of the textures run in parallel.
    /// </summary>
    /// <param name="layout">
    /// The grid to lay the frames out in (see <see cref="AtlasLayout.SourceFrame"/>), or null for the single base
    /// image. A layout that is not an atlas also gives the single image.
    /// </param>
    public static Task<Uri> StartSaveAsync(
        VtfFile vtf, string textureName, TextureRole role, AtlasLayout? layout = null, bool generateMipmaps = false)
    {
        bool atlas = layout is { IsAtlas: true };
        string suffix = atlas ? $"@atlas{layout.Value.Columns}x{layout.Value.Rows}x{layout.Value.Frames}" : string.Empty;
        TextureKey key = TextureKey.Create(textureName + suffix, role, generateMipmaps && !atlas);
        AtlasLayout? requested = atlas ? layout : null;

        return SledgeAssetCache.GetOrStartSave(key, () => Task.Run(async () =>
        {
            var timer = Stopwatch.StartNew();
            Bitmap2D bitmap = atlas
                ? VtfTextureImporter.CreateAtlasBitmap(vtf, role, requested)
                : CreateBitmap(vtf, role, generateMipmaps);
            long converted = timer.ElapsedMilliseconds;

            Uri uri = await SaveBitmapAsync(bitmap);
            ModLog.Info($"Texture '{textureName}' ({role}, {bitmap.Size.x}x{bitmap.Size.y}): converted in {converted} ms, " +
                        $"saved in {timer.ElapsedMilliseconds - converted} ms as {ModSettings.TextureSaveFormat}");
            return uri;
        }));
    }

    /// <summary>
    /// Starts converting and saving one frame of a VTF as a texture of its own (for the animation mode that swaps
    /// textures instead of shifting a sprite sheet). Cached per texture, role and frame like <see cref="StartSaveAsync"/>.
    /// </summary>
    public static Task<Uri> StartFrameSaveAsync(VtfFile vtf, string textureName, TextureRole role, int frame)
    {
        TextureKey key = TextureKey.Create($"{textureName}@frame{frame}", role);

        return SledgeAssetCache.GetOrStartSave(key, () => Task.Run(async () =>
        {
            var frames = vtf.GetBaseFrames();
            VtfImage image = frames[Math.Min(Math.Max(frame, 0), frames.Count - 1)];
            byte[] pixels = (byte[])image.GetBgra32Data().Clone();
            ApplyRoleProcessing(pixels, role);

            Bitmap2D bitmap = BitmapFactory.CreateBgra32(pixels, image.Width, image.Height, GetColorProfile(role), false, null);
            Uri uri = await SaveBitmapAsync(bitmap);
            ModLog.Debug($"Texture '{textureName}' frame {frame} ({role}) saved");
            return uri;
        }));
    }

    /// <summary>
    /// Saves a bitmap to the local database in the format of the mod setting. The engine default (lossless WebP)
    /// is slow for the big atlases of animated textures, PNG is the alternative.
    /// </summary>
    public static Task<Uri> SaveBitmapAsync(Bitmap2D bitmap) =>
        Engine.Current.LocalDB.SaveAssetAsync(bitmap, ModSettings.TextureSaveFormat, int.MaxValue, true);

    /// <summary>
    /// Attaches a texture component for a VTF on the world thread, with the filter mode the VTF asks for.
    /// </summary>
    public static async Task<StaticTexture2D> AttachTextureAsync(
        Slot slot, VtfFile vtf, string textureName, TextureRole role)
    {
        Uri uri = await StartSaveAsync(vtf, textureName, role);
        return await AttachSavedAsync(slot, vtf, uri, role);
    }

    /// <summary>
    /// The atlas layout a texture gets when it is turned into an atlas, or <see cref="AtlasLayout.None"/> when
    /// it stays a single image (atlas generation is off or the VTF has one frame).
    /// </summary>
    public static AtlasLayout GetAtlasLayout(VtfFile vtf) =>
        ModSettings.GenerateFrameAtlas ? vtf.GetAtlasLayout() : AtlasLayout.None;

    /// <summary>
    /// Like <see cref="AttachTextureAsync"/>, but lays all frames of the VTF out in a grid in one image,
    /// for materials with an AnimatedTexture proxy. With <paramref name="layout"/> the grid is the one the
    /// material plays (see <see cref="AtlasLayout.SourceFrame"/>), otherwise the VTF's own. Ends on the world thread.
    /// </summary>
    public static async Task<StaticTexture2D> AttachAtlasTextureAsync(
        Slot slot, VtfFile vtf, string textureName, TextureRole role, AtlasLayout? layout = null)
    {
        Uri uri = await StartSaveAsync(vtf, textureName, role, layout ?? vtf.GetAtlasLayout());
        return await AttachSavedAsync(slot, vtf, uri, role);
    }

    private static async Task<StaticTexture2D> AttachSavedAsync(Slot slot, VtfFile vtf, Uri uri, TextureRole role)
    {
        await default(ToWorld);
        StaticTexture2D texture = slot.AttachComponent<StaticTexture2D>();
        texture.URL.Value = uri;
        texture.IsNormalMap.Value = role.IsNormalMap();
        TextureFilterConfigurator.Apply(texture, vtf);
        return texture;
    }

    /// <summary>
    /// Saves a bitmap that was built or edited by hand and attaches a texture component for it.
    /// Ends on the world thread.
    /// </summary>
    public static async Task<StaticTexture2D> AttachBitmapAsync(Slot slot, Bitmap2D bitmap)
    {
        Uri uri = await SaveBitmapAsync(bitmap);

        await default(ToWorld);
        StaticTexture2D texture = slot.AttachComponent<StaticTexture2D>();
        texture.URL.Value = uri;
        return texture;
    }
}
