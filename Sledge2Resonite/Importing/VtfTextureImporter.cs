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

    /// <summary>
    /// Lays the frames of the VTF out in a grid (see <see cref="AtlasLayout"/>), or returns the single image
    /// when the VTF has only one frame. The layout is the one <see cref="VtfFileExtensions.GetAtlasLayout"/> reports.
    /// </summary>
    internal static Bitmap2D CreateAtlasBitmap(VtfFile vtf, TextureRole role)
    {
        List<VtfImage> frames = vtf.GetBaseFrames();
        AtlasLayout layout = vtf.GetAtlasLayout();
        ModLog.Debug($"Atlas info: {frames.Count} frames, {vtf.GetMipmapLevelCount()} mipmap levels each");

        if (!layout.IsAtlas)
        {
            return CreateSingleBitmap(vtf, role);
        }

        int frameWidth = frames[0].Width;
        int frameHeight = frames[0].Height;
        int atlasWidth = layout.AtlasWidth(frameWidth);
        int atlasHeight = layout.AtlasHeight(frameHeight);
        ModLog.Debug($"Atlas layout: {layout.Columns}x{layout.Rows} cells of {frameWidth}x{frameHeight}, {atlasWidth}x{atlasHeight} pixels");

        if (atlasWidth > AtlasLayout.MaxDimension || atlasHeight > AtlasLayout.MaxDimension)
        {
            ModLog.Info($"Warning: the frame atlas is {atlasWidth}x{atlasHeight}, which is more than {AtlasLayout.MaxDimension} pixels in one direction and may not load");
        }

        byte[] atlasData = new byte[atlasWidth * atlasHeight * BytesPerPixel];
        CopyFramesToAtlas(frames, layout, frameWidth, frameHeight, atlasData);
        TextureFactory.ApplyRoleProcessing(atlasData, role);

        return BitmapFactory.CreateBgra32(
            atlasData, atlasWidth, atlasHeight, TextureFactory.GetColorProfile(role), originalFormat: "VTF_Atlas");
    }

    /// <summary>
    /// Copies the full resolution frames into their grid cells, left to right, top to bottom.
    /// </summary>
    private static void CopyFramesToAtlas(
        List<VtfImage> frames, AtlasLayout layout, int frameWidth, int frameHeight, byte[] atlasData)
    {
        int frameStride = frameWidth * BytesPerPixel;
        int atlasStride = layout.AtlasWidth(frameWidth) * BytesPerPixel;

        for (int frame = 0; frame < frames.Count; frame++)
        {
            try
            {
                byte[] frameData = frames[frame].GetBgra32Data();
                (int cellX, int cellY) = layout.CellOrigin(frame, frameWidth, frameHeight);

                for (int y = 0; y < frameHeight; y++)
                {
                    int source = y * frameStride;
                    int target = (cellY + y) * atlasStride + cellX * BytesPerPixel;
                    Buffer.BlockCopy(frameData, source, atlasData, target, frameStride);
                }
            }
            catch (Exception ex)
            {
                ModLog.Error($"Error copying frame {frame} to atlas: {ex}");
            }
        }
    }
}
