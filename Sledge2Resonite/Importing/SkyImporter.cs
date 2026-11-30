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
        foreach (SkyFaceSlot slot in layout)
        {
            VtfFile vtf = LoadFace(set.Faces[slot.Source], slot.Source);
            if (vtf == null)
            {
                progress.Fail($"The {slot.Source} image of the sky could not be read");
                return;
            }

            vtfs[slot.Source] = vtf;
        }

        progress.Report(ImportPhases.Textures.Start, "Building the cubemap");
        int size = SkyFaces.CubeSize(vtfs.Values.Select(v => Math.Max(v.GetBaseImage().Width, v.GetBaseImage().Height)), MaxCubeSize);

        Dictionary<CubeFace, Bitmap2D> bitmaps = (await Task.WhenAll(layout.Select(slot => Task.Run(() =>
            (slot.Cube, Bitmap: PrepareFace(vtfs[slot.Source], slot.QuarterTurns, size)))))).ToDictionary(f => f.Cube, f => f.Bitmap);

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

        var skybox = root.AttachComponent<Skybox>();
        skybox.Material.Target = material;
        if (ModSettings.ActivateImportedSky)
        {
            skybox.ActiveSkybox = true;
        }

        CubemapImporter.CreateSphere(root, cubemap, true);
        progress.Done("Imported sky " + set.Name);
    }

    private static VtfFile LoadFace(string vmtPath, SkyFace face)
    {
        string name = Path.GetFileNameWithoutExtension(vmtPath);
        ContentManager content = ContentManager.ForImportedFile(vmtPath);
        Vmt vmt = Vmt.Parse(File.ReadAllText(vmtPath), name, content.LoadVmtInclude);
        if (!vmt.IsLoaded)
        {
            ModLog.Error($"{vmtPath} does not contain a material definition");
            return null;
        }

        // The "sky" shader may carry an HDR texture next to the LDR one, only the LDR one is used.
        string texture = vmt.GetString("$basetexture") ?? vmt.GetString("$hdrbasetexture") ?? vmt.GetString("$hdrcompressedtexture");
        if (texture == null)
        {
            ModLog.Error($"The {face} face {name} has no texture");
            return null;
        }

        return SledgeImporter.LoadContentTexture(content, texture);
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
