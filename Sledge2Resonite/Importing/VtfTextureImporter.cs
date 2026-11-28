using Elements.Assets;
using Elements.Core;
using FrooxEngine;
using Renderite.Shared;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Textures;
using Sledge2Resonite.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Turns a VTF texture into a grabbable quad textured with it.
/// </summary>
internal static class VtfTextureImporter
{
    private const int BytesPerPixel = 4;

    public static async Task CreateTextureQuadAsync(string textureName, VtfFile vtf, Slot slot)
    {
        ModLog.Debug("CreateTextureQuadFromVtf");
        await default(ToWorld);

        TextureRole role = TextureRoleResolver.ForStandaloneTexture(textureName, vtf);
        ModLog.Debug($"Texture role of {textureName}: {role}");

        Bitmap2D bitmap = ModSettings.GenerateFrameAtlas && vtf.GetFrameCount() > 1
            ? CreateAtlasBitmap(vtf, role)
            : CreateSingleBitmap(vtf, role);

        ModLog.Info($"Saving asset {textureName} to local database");
        Uri uri = await slot.World.Engine.LocalDB.SaveAssetAsync(bitmap);

        ModLog.Info($"Attach component 'StaticTexture2D' to {slot.Name}");
        StaticTexture2D texture = slot.AttachComponent<StaticTexture2D>();
        texture.URL.Value = uri;
        texture.IsNormalMap.Value = role.IsNormalMap();
        TextureFilterConfigurator.Apply(texture, vtf);

        ImageImporter.SetupTextureProxyComponents(slot, texture, StereoLayout.None, ImageProjection.Perspective, false);
        ImageImporter.CreateQuad(slot, texture, StereoLayout.None, true);
        slot.AttachComponent<Grabbable>().Scalable.Value = true;
    }

    private static Bitmap2D CreateSingleBitmap(VtfFile vtf, TextureRole role)
    {
        ModLog.Debug("Creating single texture");

        VtfImage baseImage = vtf.GetBaseImage();
        ModLog.Debug($"Using base mip level: {baseImage.Width}x{baseImage.Height}");

        return TextureFactory.CreateBitmap(vtf, role, originalFormat: "VTF");
    }

    internal static Bitmap2D CreateAtlasBitmap(VtfFile vtf, TextureRole role)
    {
        int mipmapLevels = vtf.GetMipmapLevelCount();
        int frameCount = vtf.GetFrameCount();
        ModLog.Debug($"Atlas info: {frameCount} frames, {mipmapLevels} mipmap levels each");

        // Existing behaviour: textures without a mipmap chain are not atlased.
        if (frameCount <= 1 || mipmapLevels <= 1)
        {
            return CreateSingleBitmap(vtf, role);
        }

        VtfImage baseImage = vtf.GetBaseImage();
        int frameWidth = baseImage.Width;
        int frameHeight = baseImage.Height;
        int atlasWidth = frameWidth * frameCount;

        byte[] atlasData = new byte[atlasWidth * frameHeight * BytesPerPixel];
        CopyFramesToAtlas(vtf, frameCount, frameWidth, frameHeight, atlasData);
        TextureFactory.ApplyRoleProcessing(atlasData, role);

        return BitmapFactory.CreateBgra32(
            atlasData, atlasWidth, frameHeight, TextureFactory.GetColorProfile(role), originalFormat: "VTF_Atlas");
    }

    /// <summary>
    /// Lays the full resolution frames out side by side, row by row.
    /// </summary>
    private static void CopyFramesToAtlas(VtfFile vtf, int frameCount, int frameWidth, int frameHeight, byte[] atlasData)
    {
        List<VtfImage> frames = vtf.Images
            .Where(image => image.Width == frameWidth && image.Height == frameHeight)
            .Take(frameCount)
            .ToList();
        ModLog.Debug($"Found {frames.Count} base resolution images for atlas");

        int frameStride = frameWidth * BytesPerPixel;
        int atlasStride = frameStride * frameCount;

        for (int frame = 0; frame < frames.Count; frame++)
        {
            try
            {
                byte[] frameData = frames[frame].GetBgra32Data();
                int frameOffset = frame * frameStride;

                for (int y = 0; y < frameHeight; y++)
                {
                    Buffer.BlockCopy(frameData, y * frameStride, atlasData, y * atlasStride + frameOffset, frameStride);
                }
            }
            catch (Exception ex)
            {
                ModLog.Error($"Error copying frame {frame} to atlas: {ex}");
            }
        }
    }
}
