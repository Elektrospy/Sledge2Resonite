using Elements.Assets;
using Elements.Core;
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
    // The raw file is 32 slices of 32x32 pixels stacked vertically into a 32x1024 image.
    private const int SliceSize = 32;
    private const int RawWidth = SliceSize;
    private const int RawHeight = SliceSize * SliceSize;

    public static async Task ImportAsync(string path, Slot targetSlot)
    {
        await default(ToBackground);

        Bitmap2D rawBitmap = TryLoadRawBitmap(path);
        if (rawBitmap == null)
        {
            return;
        }

        Bitmap3D cube = BuildCube(rawBitmap);

        // TODO: the 2D texture is only kept for debugging, remove it when done testing.
        Uri rawUri = await targetSlot.Engine.LocalDB.SaveAssetAsync(rawBitmap).ConfigureAwait(false);
        Uri cubeUri = await targetSlot.Engine.LocalDB.SaveAssetAsync(cube).ConfigureAwait(false);

        await default(ToWorld);
        AttachLutComponents(targetSlot, rawUri, cubeUri);
    }

    private static Bitmap2D TryLoadRawBitmap(string path)
    {
        try
        {
            byte[] rawBytes = File.ReadAllBytes(path);
            ModLog.Debug($"read *.raw byte size: {rawBytes.Length} of {RawWidth * RawHeight}");
            return new Bitmap2D(rawBytes, RawWidth, RawHeight, TextureFormat.RGB24, false, ColorProfile.Linear, false);
        }
        catch (Exception ex)
        {
            ModLog.Error($"Reading LUT {path} failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Each 32x32 block of the raw image becomes one depth slice of the 3D texture.
    /// </summary>
    private static Bitmap3D BuildCube(Bitmap2D raw)
    {
        var cube = new Bitmap3D(SliceSize, SliceSize, SliceSize, TextureFormat.RGB24, false, ColorProfile.Linear);

        for (int depth = 0; depth < SliceSize; depth++)
        {
            for (int y = 0; y < SliceSize; y++)
            {
                for (int x = 0; x < SliceSize; x++)
                {
                    color pixel = raw.GetPixel(x, y + depth * SliceSize);
                    cube.SetPixel(x, y, depth, in pixel);
                }
            }
        }

        return cube;
    }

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
