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
/// Turns a cubemap VTF (environment maps, "c0_0_0.hdr.vtf") into a cubemap asset with a preview sphere. HDR faces
/// (half and full floats, compressed HDR) stay HDR as a half float cubemap, other faces stay 8 bit sRGB.
/// The faces go to the engine like the sky faces (<see cref="SkyFaces.Layout"/>) but without the quarter turns the separate sky images need,
/// which is not confirmed in game.
/// </summary>
internal static class VtfCubemapImporter
{
    private const int MaxCubeSize = 4096;

    public static async Task CreateCubemapAsync(string textureName, VtfFile vtf, Slot slot, IImportProgress progress)
    {
        await default(ToBackground);

        List<VtfImage> images = vtf.GetBaseFaces();
        if (images.Count < 6)
        {
            throw new InvalidOperationException($"The cubemap has {images.Count} faces, it needs 6");
        }

        bool hdr = images[0].TryGetHdrFormat(textureName, out HdrFormat hdrFormat);
        int size = Math.Min(MaxCubeSize, images.Take(6).Max(image => Math.Max(image.Width, image.Height)));
        ModLog.Info($"Cubemap {textureName}: 6 faces of {images[0].Width}x{images[0].Height}, {(hdr ? "HDR " + hdrFormat : images[0].Format.ToString())}, cube size {size}");

        TextureFormat format = hdr ? TextureFormat.RGBAHalf : TextureFormat.BGRA32;
        ColorProfile profile = hdr ? ColorProfile.Linear : ColorProfile.sRGB;
        var cube = new BitmapCube(size, size, format, false, profile);

        IReadOnlyList<SkyFaceSlot> layout = SkyFaces.Layout(0, 0);
        for (int index = 0; index < layout.Count; index++)
        {
            SkyFaceSlot face = layout[index];
            VtfImage image = images[HdrPixels.VtfFaceIndex(face.Source)];
            progress.Report(ImportPhases.Textures.Step(index, layout.Count), $"Converting face {index + 1} of {layout.Count}");

            byte[] data = ConvertFace(image, size, hdr, hdrFormat);

            var bitmap = new Bitmap2D(data, size, size, format, false, profile, false, null);
            cube.FillFrom(bitmap, SkyImporter.ToEngineFace(face.Cube), false);
        }

        progress.Report(ImportPhases.Textures.End, "Saving the cubemap");
        Uri uri = await Engine.Current.LocalDB.SaveAssetAsync(cube);

        progress.Report(ImportPhases.Finish.Start, "Creating the cubemap");
        await default(ToWorld);
        StaticCubemap cubemap = SlotAssets.AttachCubemap(slot, uri, true, false);
        CubemapImporter.CreateSphere(slot, cubemap, true);
    }

    private static byte[] ConvertFace(VtfImage image, int size, bool hdr, HdrFormat hdrFormat)
    {
        if (hdr)
        {
            float[] pixels = image.DecodeHdr(hdrFormat);
            if (image.Width != size || image.Height != size)
            {
                pixels = SkyPixels.Resample(pixels, image.Width, image.Height, size, UvScaleOffset.Identity);
            }

            (float mean, float max) = SkyPixels.Describe(pixels);
            ModLog.Info($"Cubemap face: linear mean {mean:0.000}, max {max:0.000}");
            return SkyPixels.ToHalfRgba(pixels);
        }

        byte[] data = image.GetBgra32Data();
        if (image.Width != size || image.Height != size)
        {
            float[] resized = SkyPixels.Resample(SkyPixels.FromSrgbBgra8ToLinear(data, 1f), image.Width, image.Height, size, UvScaleOffset.Identity);
            data = SkyPixels.ToSrgbBgra8(resized);
        }

        return data;
    }
}
