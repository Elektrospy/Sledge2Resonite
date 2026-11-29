using Elements.Assets;
using Elements.Core;
using FrooxEngine;
using Renderite.Shared;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Importing;
using Sledge2Resonite.Utilities;
using System;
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
    /// Saves the converted texture to the local database. The result is cached for the rest of the import,
    /// so materials that share a texture do not decode and save it again.
    /// </summary>
    public static async Task<Uri> SaveAsync(
        Slot slot, VtfFile vtf, string textureName, TextureRole role, bool generateMipmaps = false)
    {
        TextureKey key = TextureKey.Create(textureName, role, generateMipmaps);
        if (SledgeAssetCache.TryGetSavedTexture(key, out Uri cached))
        {
            return cached;
        }

        Bitmap2D bitmap = CreateBitmap(vtf, role, generateMipmaps);
        Uri uri = await slot.World.Engine.LocalDB.SaveAssetAsync(bitmap);

        SledgeAssetCache.AddSavedTexture(key, uri);
        return uri;
    }

    /// <summary>
    /// Attaches a texture component for a VTF on the world thread, with the filter mode the VTF asks for.
    /// </summary>
    public static async Task<StaticTexture2D> AttachTextureAsync(
        Slot slot, VtfFile vtf, string textureName, TextureRole role)
    {
        Uri uri = await SaveAsync(slot, vtf, textureName, role);

        await default(ToWorld);
        StaticTexture2D texture = slot.AttachComponent<StaticTexture2D>();
        texture.URL.Value = uri;
        texture.IsNormalMap.Value = role.IsNormalMap();
        TextureFilterConfigurator.Apply(texture, vtf);
        return texture;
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
        string suffix = layout is AtlasLayout l ? $"@atlas{l.Columns}x{l.Rows}x{l.Frames}" : "@atlas";
        TextureKey key = TextureKey.Create(textureName + suffix, role, false);
        if (!SledgeAssetCache.TryGetSavedTexture(key, out Uri uri))
        {
            Bitmap2D bitmap = VtfTextureImporter.CreateAtlasBitmap(vtf, role, layout);
            uri = await slot.World.Engine.LocalDB.SaveAssetAsync(bitmap);
            SledgeAssetCache.AddSavedTexture(key, uri);
        }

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
        Uri uri = await slot.World.Engine.LocalDB.SaveAssetAsync(bitmap);

        await default(ToWorld);
        StaticTexture2D texture = slot.AttachComponent<StaticTexture2D>();
        texture.URL.Value = uri;
        return texture;
    }
}
