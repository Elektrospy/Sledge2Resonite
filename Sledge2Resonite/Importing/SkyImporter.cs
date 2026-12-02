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
/// <para>
/// Two kinds of cubemap are built. When all six faces have an HDR texture (and <c>skyPreferHdr</c> is on) the cubemap is
/// floating point (half floats, linear): "$hdrbasetexture" is read as it is, "$hdrcompressedtexture" is decoded from its
/// 8 bit encoding (<see cref="SkyPixels.DecodeCompressedHdr"/>). Otherwise it is the 8 bit sRGB cubemap of "$basetexture".
/// Either way the "$basetexturetransform" of a face is applied, Valve's skies store half of a face with "scale 1 2".
/// </para>
/// </summary>
internal static class SkyImporter
{
    private const int MaxCubeSize = 4096;

    /// <summary>The half float faces are 8 bytes a pixel, so they get a lower limit.</summary>
    private const int MaxHdrCubeSize = 2048;

    private sealed record Face(SkyFaceSlot Slot, SkyFaceMaterial Material, ContentManager Content, string Name);

    public static async Task ImportAsync(SkySet set, ImportProgress progress)
    {
        progress.Report(ImportPhases.Load.Start, "Reading the sky");

        IReadOnlyList<SkyFaceSlot> layout = SkyFaces.Layout(ModSettings.SkyUpQuarterTurns, ModSettings.SkyDownQuarterTurns);
        var faces = new List<Face>();
        foreach (SkyFaceSlot slot in layout)
        {
            Face face = ReadFace(set.Faces[slot.Source], slot);
            if (face == null)
            {
                progress.Fail($"The {slot.Source} material of the sky could not be read");
                return;
            }

            faces.Add(face);
        }

        // The HDR textures are used only when every textured face has one that loads, so the sky is never half HDR.
        Dictionary<SkyFace, VtfFile> hdrTextures = ModSettings.SkyPreferHdr ? TryLoadHdr(set, faces) : null;

        BitmapCube cube;
        if (hdrTextures != null)
        {
            progress.Report(ImportPhases.Textures.Start, "Building the HDR cubemap");
            cube = await Task.Run(() => BuildHdrCube(faces, hdrTextures));
        }
        else
        {
            var ldrTextures = new Dictionary<SkyFace, VtfFile>();
            foreach (Face face in faces.Where(f => f.Material.HasTexture))
            {
                // A sky that only names an HDR texture still imports, as 8 bit.
                string path = face.Material.LdrTexture ?? face.Material.HdrTexture;
                VtfFile vtf = SledgeImporter.LoadContentTexture(face.Content, path);
                if (vtf == null)
                {
                    progress.Fail($"The {face.Slot.Source} image of the sky could not be read");
                    return;
                }

                ldrTextures[face.Slot.Source] = vtf;
            }

            progress.Report(ImportPhases.Textures.Start, "Building the cubemap");
            cube = await Task.Run(() => BuildLdrCube(faces, ldrTextures));
        }

        // The material has one tint, the first textured face's, see SkyFaces.CommonTint.
        // An 8 bit sky is shown at twice its texture so it matches the HDR version of the same sky (SkyFaces.LdrSkyBrightness).
        float ldrBoost = hdrTextures == null && faces.Any(f => f.Material.HasTexture) ? SkyFaces.LdrSkyBrightness : 1f;
        float[] skyTint = SkyFaces.ApplyBrightness(SkyFaces.CommonTint(faces.Where(f => f.Material.HasTexture).Select(f => f.Material.Tint).ToList(), out bool tintsDiffer), ModSettings.SkyBrightness * ldrBoost);
        if (tintsDiffer)
        {
            ModLog.Info($"Sky {set.Name}: the faces have different $color values, the first one is used for the whole sky");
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

    /// <summary>Parses the material of a face. Null when it cannot be read.</summary>
    private static Face ReadFace(string vmtPath, SkyFaceSlot slot)
    {
        string name = Path.GetFileNameWithoutExtension(vmtPath);
        ContentManager content = ContentManager.ForImportedFile(vmtPath);
        Vmt vmt = Vmt.Parse(File.ReadAllText(vmtPath), name, content.LoadVmtInclude);
        if (!vmt.IsLoaded)
        {
            ModLog.Error($"{vmtPath} does not contain a material definition");
            return null;
        }

        SkyFaceMaterial material = SkyFaceMaterial.FromVmt(vmt);
        if (!material.HasTexture)
        {
            ModLog.Info($"The {slot.Source} face {name} has no texture, using its color ({material.SolidColor[0]}, {material.SolidColor[1]}, {material.SolidColor[2]})");
        }

        return new Face(slot, material, content, name);
    }

    /// <summary>
    /// The HDR texture of every textured face, or null when the sky has none or one of them is missing (the 8 bit
    /// sky is used then, with a log line saying why).
    /// </summary>
    private static Dictionary<SkyFace, VtfFile> TryLoadHdr(SkySet set, List<Face> faces)
    {
        List<Face> textured = faces.Where(f => f.Material.HasTexture).ToList();
        if (textured.Count == 0 || textured.All(f => f.Material.HdrTexture == null))
        {
            return null;
        }

        var loaded = new Dictionary<SkyFace, VtfFile>();
        foreach (Face face in textured)
        {
            string path = face.Material.HdrTexture;
            VtfFile vtf = path == null ? null : SledgeImporter.LoadContentTexture(face.Content, path);
            if (vtf == null)
            {
                ModLog.Info($"Sky {set.Name}: the {face.Slot.Source} face has no usable HDR texture ({path ?? "none named"}), using the 8 bit textures");
                return null;
            }

            loaded[face.Slot.Source] = vtf;
        }

        return loaded;
    }

    private static BitmapCube BuildHdrCube(List<Face> faces, Dictionary<SkyFace, VtfFile> textures)
    {
        int size = SkyFaces.CubeSize(
            faces.Where(f => textures.ContainsKey(f.Slot.Source)).Select(f => EdgeOf(f, textures[f.Slot.Source])),
            MaxHdrCubeSize, SkyFaces.SolidCubeSize);

        var cube = new BitmapCube(size, size, TextureFormat.RGBAHalf, false, ColorProfile.Linear);
        var built = faces.AsParallel().Select(face => (face.Slot.Cube, Pixels: BuildHdrFace(face, textures, size))).ToList();
        foreach ((CubeFace cubeFace, float[] pixels) in built)
        {
            var bitmap = new Bitmap2D(SkyPixels.ToHalfRgba(pixels), size, size, TextureFormat.RGBAHalf, false, ColorProfile.Linear, false, null);
            cube.FillFrom(bitmap, ToEngineFace(cubeFace), false);
        }

        return cube;
    }

    private static float[] BuildHdrFace(Face face, Dictionary<SkyFace, VtfFile> textures, int size)
    {
        float[] pixels;
        if (textures.TryGetValue(face.Slot.Source, out VtfFile vtf))
        {
            VtfImage image = vtf.GetBaseImage();
            float[] source = image.Format == VtfImageFormat.Rgba16161616F
                ? SkyPixels.FromHalfRgba(image.Data, image.Width * image.Height)
                : SkyPixels.DecodeCompressedHdr(image.GetBgra32Data());

            UvScaleOffset transform = face.Material.TransformFor(image.Width, image.Height, SkyFaces.IsSide(face.Slot.Source));
            pixels = image.Width == size && image.Height == size && transform.Equals(UvScaleOffset.Identity)
                ? source
                : SkyPixels.Resample(source, image.Width, image.Height, size, transform);
        }
        else
        {
            pixels = SkyPixels.Solid(face.Material.SolidColor, size, linear: true);
        }

        return SkyPixels.RotateQuarterTurns(pixels, size, face.Slot.QuarterTurns);
    }

    private static BitmapCube BuildLdrCube(List<Face> faces, Dictionary<SkyFace, VtfFile> textures)
    {
        int size = SkyFaces.CubeSize(
            faces.Where(f => textures.ContainsKey(f.Slot.Source)).Select(f => EdgeOf(f, textures[f.Slot.Source])),
            MaxCubeSize, SkyFaces.SolidCubeSize);

        var cube = new BitmapCube(size, size, TextureFormat.BGRA32, false, ColorProfile.sRGB);
        var built = faces.AsParallel().Select(face => (face.Slot.Cube, Bitmap: BuildLdrFace(face, textures, size))).ToList();
        foreach ((CubeFace cubeFace, Bitmap2D bitmap) in built)
        {
            cube.FillFrom(bitmap, ToEngineFace(cubeFace), false);
        }

        return cube;
    }

    private static Bitmap2D BuildLdrFace(Face face, Dictionary<SkyFace, VtfFile> textures, int size)
    {
        if (!textures.TryGetValue(face.Slot.Source, out VtfFile vtf))
        {
            byte[] solid = SkyPixels.ToBgra8(SkyPixels.RotateQuarterTurns(SkyPixels.Solid(face.Material.SolidColor, size, linear: false), size, face.Slot.QuarterTurns));
            return BitmapFactory.CreateBgra32(solid, size, size, ColorProfile.sRGB, false, null);
        }

        VtfImage baseImage = vtf.GetBaseImage();
        UvScaleOffset transform = face.Material.TransformFor(baseImage.Width, baseImage.Height, SkyFaces.IsSide(face.Slot.Source));
        if (!transform.Equals(UvScaleOffset.Identity))
        {
            // The image covers only part of the face (Valve's "scale 1 2"), which a plain rescale would stretch.
            VtfImage image = baseImage;
            float[] source = SkyPixels.FromBgra8(image.GetBgra32Data());
            float[] pixels = SkyPixels.RotateQuarterTurns(SkyPixels.Resample(source, image.Width, image.Height, size, transform), size, face.Slot.QuarterTurns);
            return BitmapFactory.CreateBgra32(SkyPixels.ToBgra8(pixels), size, size, ColorProfile.sRGB, false, null);
        }

        Bitmap2D bitmap = TextureFactory.CreateBitmap(vtf, TextureRole.Albedo);
        if (bitmap.Size.x != size || bitmap.Size.y != size)
        {
            bitmap = bitmap.GetRescaled(new int2(size, size));
        }

        for (int turn = 0; turn < face.Slot.QuarterTurns; turn++)
        {
            bitmap = bitmap.Rotate90CW();
        }

        return bitmap;
    }

    private static int EdgeOf(Face face, VtfFile vtf)
    {
        VtfImage image = vtf.GetBaseImage();
        return face.Material.EffectiveEdge(image.Width, image.Height, SkyFaces.IsSide(face.Slot.Source));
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
