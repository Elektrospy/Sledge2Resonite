using Elements.Assets;
using FrooxEngine;
using Renderite.Shared;
using System;
using System.IO;
using System.Threading.Tasks;
using File = System.IO.File;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Imports Source engine color correction LUTs (*.raw) as 32x32x32 3D textures.
/// </summary>
internal static class LutImporter
{
    public static async Task ImportAsync(string path, Slot targetSlot)
    {
        await default(ToBackground);

        byte[] rawBytes = TryReadRawBytes(path);
        if (rawBytes == null)
        {
            return;
        }

        Bitmap2D rawBitmap = new(
            rawBytes, LutLayout.RawWidth, LutLayout.RawHeight, TextureFormat.RGB24, false, ColorProfile.Linear, false);
        Bitmap3D cube = BuildCube(rawBytes);

        // TODO: the 2D texture is only kept for debugging, remove it when done testing.
        Uri rawUri = await targetSlot.Engine.LocalDB.SaveAssetAsync(rawBitmap).ConfigureAwait(false);
        Uri cubeUri = await targetSlot.Engine.LocalDB.SaveAssetAsync(cube).ConfigureAwait(false);

        await default(ToWorld);
        AttachLutComponents(targetSlot, rawUri, cubeUri);
    }

    /// <summary>
    /// Reads the file and checks that it has the size of a 32x32x32 LUT, so a different file does not end
    /// up as a garbled texture.
    /// </summary>
    private static byte[] TryReadRawBytes(string path)
    {
        try
        {
            byte[] rawBytes = File.ReadAllBytes(path);
            ModLog.Debug($"read *.raw byte size: {rawBytes.Length} of {LutLayout.ExpectedByteCount}");

            if (!LutLayout.IsValidLength(rawBytes.Length))
            {
                ModLog.Error($"LUT {path} has {rawBytes.Length} bytes, a 32x32x32 RGB LUT has {LutLayout.ExpectedByteCount}");
                return null;
            }

            return rawBytes;
        }
        catch (Exception ex)
        {
            ModLog.Error($"Reading LUT {path} failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Each 32x32 block of the raw data is one depth slice of the 3D texture, which is the order the
    /// volume expects its data in, so the bytes are used as they are (copied, the 2D texture owns the original).
    /// </summary>
    private static Bitmap3D BuildCube(byte[] rawBytes) =>
        new((byte[])rawBytes.Clone(), LutLayout.SliceSize, LutLayout.SliceSize, LutLayout.SliceSize,
            TextureFormat.RGB24, false, ColorProfile.Linear);

    private static void AttachLutComponents(Slot slot, Uri rawUri, Uri cubeUri)
    {
        bool linear = ModSettings.ImportLutAsLinear;

        var rawTexture = slot.AttachComponent<StaticTexture2D>();
        rawTexture.URL.Value = rawUri;
        rawTexture.FilterMode.Value = TextureFilterMode.Point;

        var lutTexture = slot.AttachComponent<StaticTexture3D>();
        lutTexture.URL.Value = cubeUri;
        lutTexture.FilterMode.Value = TextureFilterMode.Anisotropic;
        lutTexture.AnisotropicLevel.Value = 16;
        lutTexture.DirectLoad.Value = true;
        lutTexture.PreferredFormat.Value = TextureCompression.RawRGBA;
        lutTexture.PreferredProfile.Value = linear ? ColorProfile.Linear : ColorProfile.sRGB;

        var lutMaterial = slot.AttachComponent<LUT_Material>();
        lutMaterial.LUT.Target = lutTexture;
        // Mirrors the original behaviour: UseSRGB follows the "linear" setting.
        lutMaterial.UseSRGB.Value = linear;

        MaterialOrb.ConstructMaterialOrb(lutMaterial, slot);
    }
}
