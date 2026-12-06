using Elements.Assets;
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
/// Turns a volume texture VTF (several depth slices) into a 3D texture on a grabbable slot. There is nothing
/// to show it on, it is meant to be plugged into a material or a LUT that takes a 3D texture.
/// </summary>
internal static class VtfVolumeImporter
{
    public static async Task CreateVolumeAsync(string textureName, VtfFile vtf, Slot slot, IImportProgress progress)
    {
        await default(ToBackground);

        List<VtfImage> slices = vtf.GetBaseSlices();
        int width = slices[0].Width;
        int height = slices[0].Height;
        if (slices.Any(slice => slice.Width != width || slice.Height != height))
        {
            throw new InvalidOperationException("The slices of the volume texture have different sizes");
        }

        bool hdr = slices[0].TryGetHdrFormat(textureName, out HdrFormat hdrFormat);
        TextureRole role = TextureRoleResolver.ForStandaloneTexture(textureName, vtf);
        TextureFormat format = hdr ? TextureFormat.RGBAHalf : TextureFormat.BGRA32;
        ColorProfile profile = hdr ? ColorProfile.Linear : TextureFactory.GetColorProfile(role);
        ModLog.Info($"Volume texture {textureName}: {width}x{height}x{slices.Count}, {(hdr ? "HDR " + hdrFormat : slices[0].Format.ToString())}");

        progress.Report(ImportPhases.Textures.Map(0f), "Converting");
        var parts = new byte[slices.Count][];
        for (int i = 0; i < slices.Count; i++)
        {
            parts[i] = hdr ? SkyPixelsHalf(slices[i], hdrFormat) : slices[i].GetBgra32Data();
        }

        byte[] data = new byte[parts.Sum(part => part.Length)];
        int offset = 0;
        foreach (byte[] part in parts)
        {
            Buffer.BlockCopy(part, 0, data, offset, part.Length);
            offset += part.Length;
        }

        var bitmap = new Bitmap3D(data, width, height, slices.Count, format, false, profile);

        progress.Report(ImportPhases.Textures.End, "Saving the volume texture");
        Uri uri = await Engine.Current.LocalDB.SaveAssetAsync(bitmap);

        progress.Report(ImportPhases.Finish.Start, "Creating the volume texture");
        await default(ToWorld);
        var texture = slot.AttachComponent<StaticTexture3D>();
        texture.URL.Value = uri;
        texture.DirectLoad.Value = true;
        slot.AttachComponent<Grabbable>().Scalable.Value = true;
    }

    private static byte[] SkyPixelsHalf(VtfImage image, HdrFormat format) =>
        SkyPixels.ToHalfRgba(image.DecodeHdr(format));
}
