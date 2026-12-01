using Elements.Assets;
using Elements.Core;
using FrooxEngine;
using Renderite.Shared;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Content;
using Sledge2Resonite.Materials;
using Sledge2Resonite.Textures;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Imports the six material files of a Source sky (see <see cref="SkyFaces"/>) as one cubemap. The result is a slot with a
/// <see cref="Projection360Material"/> that shows the cubemap, a <see cref="Skybox"/> component that uses it (made the
/// skybox of the world only with the setting <c>activateImportedSky</c>) and a preview sphere, like the engine's own
/// cubemap importer makes.
/// </summary>
internal static class SkyImporter
{
    private const int MaxCubeSize = 4096;

    public static async Task ImportAsync(SkySet set, ImportProgress progress)
    {
        progress.Report(ImportPhases.Load.Start, "Reading the sky");
        if (set.IsHdr)
        {
            ModLog.Info($"Sky {set.Name} is an HDR sky: only 8 bit of it is imported, see stage 12 of the design document");
        }

        IReadOnlyList<SkyFaceSlot> layout = SkyFaces.Layout(ModSettings.SkyUpQuarterTurns, ModSettings.SkyDownQuarterTurns);
        var vtfs = new Dictionary<SkyFace, VtfFile>();
        var solids = new Dictionary<SkyFace, byte[]>();
        var tints = new List<float[]>();
        foreach (SkyFaceSlot slot in layout)
        {
            if (!LoadFace(set.Faces[slot.Source], slot.Source, out VtfFile vtf, out byte[] solid, out float[] tint))
            {
                progress.Fail($"The {slot.Source} image of the sky could not be read");
                return;
            }

            if (vtf != null)
            {
                vtfs[slot.Source] = vtf;
                tints.Add(tint);
            }
            else
            {
                solids[slot.Source] = solid;
            }
        }

        float[] skyTint = SkyFaces.CommonTint(tints, out bool tintsDiffer);
        if (tintsDiffer)
        {
            ModLog.Info($"Sky {set.Name}: the faces have different $color values, the first one is used for the whole sky");
        }

        progress.Report(ImportPhases.Textures.Start, "Building the cubemap");
        int size = vtfs.Count == 0
            ? SkyFaces.SolidCubeSize
            : SkyFaces.CubeSize(vtfs.Values.Select(v => Math.Max(v.GetBaseImage().Width, v.GetBaseImage().Height)), MaxCubeSize);

        Dictionary<CubeFace, Bitmap2D> bitmaps = (await Task.WhenAll(layout.Select(slot => Task.Run(() =>
            (slot.Cube, Bitmap: vtfs.TryGetValue(slot.Source, out VtfFile vtf)
                ? PrepareFace(vtf, slot.QuarterTurns, size)
                : SolidFace(solids[slot.Source], size)))))).ToDictionary(f => f.Cube, f => f.Bitmap);

        var cube = new BitmapCube(size, size, bitmaps[CubeFace.PosX].Format, false, ColorProfile.sRGB);
        foreach ((CubeFace face, Bitmap2D bitmap) in bitmaps)
        {
            cube.FillFrom(bitmap, ToEngineFace(face), false);
        }

        progress.Report(ImportPhases.Textures.End, "Saving the cubemap");
        Uri uri = await Engine.Current.LocalDB.SaveAssetAsync(cube);

        await default(ToWorld);
        Slot root = Engine.Current.WorldManager.FocusedWorld.AddSlot("Sky: " + set.Name);
        progress.PlaceSlot(root);
        await progress.AttachAsync(root);

        StaticCubemap cubemap = SlotAssets.AttachCubemap(root, uri, true, false);
        var material = root.AttachComponent<Projection360Material>();
        material.Cubemap.Target = cubemap;
        material.Tint.Value = new colorX(new float4(skyTint[0], skyTint[1], skyTint[2], 1f));

        var skybox = root.AttachComponent<Skybox>();
        skybox.Material.Target = material;
        if (ModSettings.ActivateImportedSky)
        {
            skybox.ActiveSkybox = true;
        }

        CubemapImporter.CreateSphere(root, cubemap, true);
        progress.Done("Imported sky " + set.Name);
    }

    /// <summary>
    /// Reads one face. A face with a texture gives its VTF, one without gives its solid color (see
    /// <see cref="SkyFaces.SolidColor"/>). False when the material or its texture cannot be read.
    /// </summary>
    private static bool LoadFace(string vmtPath, SkyFace face, out VtfFile vtf, out byte[] solid, out float[] tint)
    {
        vtf = null;
        solid = null;
        tint = null;

        string name = Path.GetFileNameWithoutExtension(vmtPath);
        ContentManager content = ContentManager.ForImportedFile(vmtPath);
        Vmt vmt = Vmt.Parse(File.ReadAllText(vmtPath), name, content.LoadVmtInclude);
        if (!vmt.IsLoaded)
        {
            ModLog.Error($"{vmtPath} does not contain a material definition");
            return false;
        }

        // The "sky" shader may carry an HDR texture next to the LDR one, only the LDR one is used.
        string texture = vmt.GetString("$basetexture") ?? vmt.GetString("$hdrbasetexture") ?? vmt.GetString("$hdrcompressedtexture");
        if (texture == null)
        {
            solid = SkyFaces.SolidColor(vmt);
            ModLog.Info($"The {face} face {name} has no texture, using its color ({solid[0]}, {solid[1]}, {solid[2]})");
            return true;
        }

        vtf = SledgeImporter.LoadContentTexture(content, texture);
        tint = SkyFaces.TextureTint(vmt);
        return vtf != null;
    }

    /// <summary>A face of one color, as a bitmap of the cube size.</summary>
    private static Bitmap2D SolidFace(byte[] rgb, int size)
    {
        var pixels = new byte[size * size * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = rgb[2];
            pixels[i + 1] = rgb[1];
            pixels[i + 2] = rgb[0];
            pixels[i + 3] = 255;
        }

        return BitmapFactory.CreateBgra32(pixels, size, size, ColorProfile.sRGB, false, null);
    }

    /// <summary>One face as a bitmap of the cube size, rotated. Works on a copy of the VTF data.</summary>
    private static Bitmap2D PrepareFace(VtfFile vtf, int quarterTurns, int size)
    {
        Bitmap2D bitmap = TextureFactory.CreateBitmap(vtf, TextureRole.Albedo);
        if (bitmap.Size.x != size || bitmap.Size.y != size)
        {
            bitmap = bitmap.GetRescaled(new int2(size, size));
        }

        for (int turn = 0; turn < quarterTurns; turn++)
        {
            bitmap = bitmap.Rotate90CW();
        }

        return bitmap;
    }

    private static BitmapCube.Face ToEngineFace(CubeFace face) => face switch
    {
        CubeFace.PosX => BitmapCube.Face.PosX,
        CubeFace.NegX => BitmapCube.Face.NegX,
        CubeFace.PosY => BitmapCube.Face.PosY,
        CubeFace.NegY => BitmapCube.Face.NegY,
        CubeFace.PosZ => BitmapCube.Face.PosZ,
        _ => BitmapCube.Face.NegZ,
    };
}
