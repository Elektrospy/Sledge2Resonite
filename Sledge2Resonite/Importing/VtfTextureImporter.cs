using Elements.Assets;
using Elements.Core;
using FrooxEngine;
using Renderite.Shared;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Materials;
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

    public static async Task CreateTextureQuadAsync(string textureName, VtfFile vtf, Slot slot, IImportProgress progress)
    {
        ModLog.Debug("CreateTextureQuadFromVtf");
        await default(ToWorld);

        // Cubemaps and volume textures are not a picture, they become the matching asset.
        VtfKind kind = vtf.GetKind();
        if (kind == VtfKind.Cubemap)
        {
            await VtfCubemapImporter.CreateCubemapAsync(textureName, vtf, slot, progress);
            return;
        }

        if (kind == VtfKind.Volume)
        {
            await VtfVolumeImporter.CreateVolumeAsync(textureName, vtf, slot, progress);
            return;
        }

        TextureRole role = TextureRoleResolver.ForStandaloneTexture(textureName, vtf);
        ModLog.Debug($"Texture role of {textureName}: {role}");

        progress.Report(ImportPhases.Textures.Map(0f), "Converting");
        await default(ToBackground);
        bool hdr = vtf.GetBaseImage().TryGetHdrFormat(textureName, out HdrFormat hdrFormat);
        Bitmap2D bitmap;
        if (hdr)
        {
            bitmap = CreateHdrBitmap(textureName, vtf, hdrFormat);
        }
        else if (ModSettings.GenerateFrameAtlas && vtf.GetFrameCount() > 1)
        {
            bitmap = CreateAtlasBitmap(vtf, role);
        }
        else
        {
            bitmap = CreateSingleBitmap(vtf, role);
        }

        progress.Report(ImportPhases.Textures.Map(0.5f), "Saving");
        ModLog.Info($"Saving asset {textureName} to local database");
        Uri uri = await TextureFactory.SaveBitmapAsync(bitmap);

        progress.Report(ImportPhases.Finish.Start, "Creating the texture quad");
        await default(ToWorld);

        ModLog.Info($"Attach component 'StaticTexture2D' to {slot.Name}");
        StaticTexture2D texture = slot.AttachComponent<StaticTexture2D>();
        texture.URL.Value = uri;
        texture.IsNormalMap.Value = !hdr && role.IsNormalMap();
        TextureFilterConfigurator.Apply(texture, vtf);

        ImageImporter.SetupTextureProxyComponents(slot, texture, StereoLayout.None, ImageProjection.Perspective, false);
        ImageImporter.CreateQuad(slot, texture, StereoLayout.None, true);
        slot.AttachComponent<Grabbable>().Scalable.Value = true;
    }

    /// <summary>
    /// A high dynamic range texture as a half float image, so values above 1 survive. Only the first frame is used.
    /// </summary>
    private static Bitmap2D CreateHdrBitmap(string textureName, VtfFile vtf, HdrFormat format)
    {
        VtfImage image = vtf.GetBaseImage();
        ModLog.Info($"HDR texture {textureName}: {image.Width}x{image.Height}, {format}" + (vtf.GetFrameCount() > 1 ? ", only the first frame is used" : string.Empty));

        float[] pixels = image.DecodeHdr(format);
        (float mean, float max) = SkyPixels.Describe(pixels);
        ModLog.Info($"HDR texture {textureName}: linear mean {mean:0.000}, max {max:0.000}");

        byte[] data = SkyPixels.ToHalfRgba(pixels);
        return new Bitmap2D(data, image.Width, image.Height, TextureFormat.RGBAHalf, false, ColorProfile.Linear, false, null);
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
    /// when the VTF has only one frame. Without <paramref name="requested"/> the layout is the one
    /// <see cref="VtfFileExtensions.GetAtlasLayout"/> reports. A material's maps all share one scale and offset,
    /// so they are imported with the layout of the material, whatever their own frame count is.
    /// </summary>
    internal static Bitmap2D CreateAtlasBitmap(VtfFile vtf, TextureRole role, AtlasLayout? requested = null)
    {
        AtlasLayout layout = requested ?? vtf.GetAtlasLayout();
        if (!layout.IsAtlas)
        {
            return CreateSingleBitmap(vtf, role);
        }

        byte[] atlasData = CreateAtlasPixels(vtf, role, layout, out int atlasWidth, out int atlasHeight);
        return BitmapFactory.CreateBgra32(
            atlasData, atlasWidth, atlasHeight, TextureFactory.GetColorProfile(role), originalFormat: "VTF_Atlas");
    }

    /// <summary>
    /// The BGRA pixels of the atlas of <paramref name="layout"/> with the role's conversion applied. Cell
    /// <c>n</c> holds the frame <see cref="AtlasLayout.SourceFrame"/> picks, so a VTF with another number of
    /// frames than the layout is spread evenly over it and a single image fills every cell.
    /// </summary>
    internal static byte[] CreateAtlasPixels(
        VtfFile vtf, TextureRole role, AtlasLayout layout, out int atlasWidth, out int atlasHeight)
    {
        List<VtfImage> frames = vtf.GetBaseFrames();
        ModLog.Debug($"Atlas info: {frames.Count} frames, {vtf.GetMipmapLevelCount()} mipmap levels each");

        int frameWidth = frames[0].Width;
        int frameHeight = frames[0].Height;
        atlasWidth = layout.AtlasWidth(frameWidth);
        atlasHeight = layout.AtlasHeight(frameHeight);
        ModLog.Debug($"Atlas layout: {layout.Columns}x{layout.Rows} cells of {frameWidth}x{frameHeight}, {atlasWidth}x{atlasHeight} pixels");

        if (frames.Count != layout.Frames)
        {
            ModLog.Info($"The texture has {frames.Count} frames but its material plays {layout.Frames}, the frames are resampled to match");
        }

        if (atlasWidth > AtlasLayout.MaxDimension || atlasHeight > AtlasLayout.MaxDimension)
        {
            ModLog.Info($"Warning: the frame atlas is {atlasWidth}x{atlasHeight}, which is more than {AtlasLayout.MaxDimension} pixels in one direction and may not load");
        }

        byte[] atlasData = new byte[atlasWidth * atlasHeight * BytesPerPixel];
        CopyFramesToAtlas(frames, layout, frameWidth, frameHeight, atlasData);
        TextureFactory.ApplyRoleProcessing(atlasData, role);
        return atlasData;
    }

    /// <summary>
    /// Copies the full resolution frames into their grid cells, left to right, top to bottom. Cells do not overlap,
    /// so they can be filled in parallel.
    /// </summary>
    private static void CopyFramesToAtlas(
        List<VtfImage> frames, AtlasLayout layout, int frameWidth, int frameHeight, byte[] atlasData)
    {
        int frameStride = frameWidth * BytesPerPixel;
        int atlasStride = layout.AtlasWidth(frameWidth) * BytesPerPixel;
        // Every frame is decoded once, even when it fills several cells, and the cells are filled in parallel.
        var decoded = frames.Select(frame => new Lazy<byte[]>(frame.GetBgra32Data)).ToArray();

        Parallel.For(0, layout.Frames, cell =>
        {
            int frame = layout.SourceFrame(cell, frames.Count);
            try
            {
                byte[] frameData = decoded[frame].Value;
                (int cellX, int cellY) = layout.CellOrigin(cell, frameWidth, frameHeight);

                for (int y = 0; y < frameHeight; y++)
                {
                    int source = y * frameStride;
                    int target = ((cellY + y) * atlasStride) + (cellX * BytesPerPixel);
                    Buffer.BlockCopy(frameData, source, atlasData, target, frameStride);
                }
            }
            catch (Exception ex)
            {
                ModLog.Error($"Error copying frame {frame} to atlas cell {cell}: {ex}");
            }
        });
    }
}
