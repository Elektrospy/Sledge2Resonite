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
/// Two sources are used and both end as the same kind of cubemap, floating point (half floats, linear). When all six faces
/// have an HDR texture (and <c>skyPreferHdr</c> is on) "$hdrbasetexture" is read as it is and "$hdrcompressedtexture" is
/// decoded from its 8 bit encoding (<see cref="SkyPixels.DecodeCompressedHdr"/>). Otherwise the 8 bit "$basetexture" is
/// converted from sRGB to linear and multiplied by <see cref="SkyFaces.LdrSkyBrightness"/> in the pixels, so it has the
/// same brightness as the HDR version of the sky and the material tint stays at the sky's own tint.
/// Either way the "$basetexturetransform" of a face is applied, Valve's skies store half of a face with "scale 1 2".
/// </para>
/// </summary>
internal static class SkyImporter
{
    /// <summary>The edge limit of a sky made from 8 bit textures.</summary>
    private const int MaxCubeSize = 4096;

    /// <summary>The HDR faces are half floats, 8 bytes a pixel, and come from bigger sources, so they get a lower limit.</summary>
    private const int MaxHdrCubeSize = 2048;

    private sealed record Face(SkyFaceSlot Slot, SkyFaceMaterial Material, ContentManager Content, string Name);

    public static async Task ImportAsync(SkySet set, ImportProgress progress)
    {
        // The slot of the sky comes first, since the progress indicator is a child of it: made only when the cubemap is
        // built, which is almost the end, the indicator would show up just before the import is done. The slot is placed and
        // gets its indicator right away, then the work goes on in the background.
        await default(ToWorld);
        Slot root = Engine.Current.WorldManager.FocusedWorld.AddSlot("Sky: " + set.Name);
        progress.PlaceSlot(root);
        await progress.AttachAsync(root);
        await default(ToBackground);

        bool imported = false;
        try
        {
            imported = await ImportIntoAsync(set, progress, root);
        }
        finally
        {
            if (!imported)
            {
                // Nothing was made on the slot, or the import broke off: the slot goes once the failure message was readable.
                RemoveLater(root, ImportProgress.FailedVisibleSeconds + 1f);
            }
        }
    }

    /// <summary>Imports the sky onto <paramref name="root"/>. False after a failure that was reported, the slot is removed then.</summary>
    private static async Task<bool> ImportIntoAsync(SkySet set, ImportProgress progress, Slot root)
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
                return false;
            }

            faces.Add(face);
        }

        // The HDR textures are used only when every textured face has one that loads, so the sky is never half HDR.
        Dictionary<SkyFace, VtfFile> hdrTextures = ModSettings.SkyPreferHdr ? TryLoadHdr(set, faces) : null;

        BitmapCube cube;
        // An empty set of HDR textures must not take the HDR branch: every face would fall back to its solid color and the
        // sky would show blank.
        if (SkyFaces.UsesHdr(faces.Select(f => f.Material), hdrTextures?.Count ?? 0))
        {
            progress.Report(ImportPhases.Textures.Start, "Building the HDR cubemap");
            float hdrGain = await Task.Run(() => MatchHdrToLdr(set.Name, faces, hdrTextures));
            cube = await Task.Run(() => BuildHdrCube(faces, hdrTextures, progress, hdrGain));
        }
        else
        {
            var ldrTextures = new Dictionary<SkyFace, VtfFile>();
            foreach (Face face in faces.Where(f => f.Material.HasTexture))
            {
                // A sky that only names an HDR texture still imports, as 8 bit.
                string path = face.Material.LdrTexture ?? face.Material.HdrTexture;
                VtfFile vtf = SledgeImporter.LoadContentTexture(face.Content, path);
                if (vtf is null)
                {
                    progress.Fail($"The {face.Slot.Source} image of the sky could not be read");
                    return false;
                }

                ldrTextures[face.Slot.Source] = vtf;
            }

            progress.Report(ImportPhases.Textures.Start, "Building the cubemap");
            cube = await Task.Run(() => BuildLdrCube(faces, ldrTextures, progress));
        }

        // The material has one tint, the first textured face's, see SkyFaces.CommonTint. The brightness of an 8 bit sky
        // relative to an HDR one is already in the pixels (BuildLdrFace), a tint above 1 was not applied by the viewer.
        float[] skyTint = SkyFaces.ApplyBrightness(SkyFaces.CommonTint(faces.Where(f => f.Material.HasTexture).Select(f => f.Material.Tint).ToList(), out bool tintsDiffer), ModSettings.SkyBrightness);
        if (tintsDiffer)
        {
            ModLog.Info($"Sky {set.Name}: the faces have different $color values, the first one is used for the whole sky");
        }

        progress.Report(ImportPhases.Textures.End, "Saving the cubemap");
        Uri uri = await Engine.Current.LocalDB.SaveAssetAsync(cube);

        await default(ToWorld);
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
        return true;
    }

    /// <summary>Destroys <paramref name="slot"/> after <paramref name="seconds"/>. Can be called from any thread.</summary>
    private static void RemoveLater(Slot slot, float seconds)
    {
        try
        {
            World world = slot.World;
            world.RunSynchronously(() => world.RunInSeconds(seconds, () =>
            {
                if (!slot.IsRemoved)
                {
                    slot.Destroy();
                }
            }));
        }
        catch (Exception ex)
        {
            ModLog.Debug($"Removing the slot of a failed sky import failed: {ex.Message}");
        }
    }

    /// <summary>Parses the material of a face. Null when it cannot be read.</summary>
    private static Face ReadFace(string vmtPath, SkyFaceSlot slot)
    {
        string name = Path.GetFileNameWithoutExtension(vmtPath);
        ContentManager content = ContentManager.ForImportedFile(vmtPath, ModSettings.ContentSearchPaths, ModSettings.SearchSteamLibraries, ModSettings.SteamPath);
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
    /// The HDR texture of every textured face, or an empty collection when the sky has none or one of them is missing (the 8 bit
    /// sky is used then, with a log line saying why).
    /// </summary>
    private static Dictionary<SkyFace, VtfFile> TryLoadHdr(SkySet set, List<Face> faces)
    {
        List<Face> textured = faces.Where(f => f.Material.HasTexture).ToList();
        if (textured.Count == 0 || textured.All(f => f.Material.HdrTexture == null))
        {
            return [];
        }

        var loaded = new Dictionary<SkyFace, VtfFile>();
        foreach (Face face in textured)
        {
            string path = face.Material.HdrTexture;
            VtfFile vtf = path == null ? null : SledgeImporter.LoadContentTexture(face.Content, path);
            if (vtf is null)
            {
                ModLog.Info($"Sky {set.Name}: the {face.Slot.Source} face has no usable HDR texture ({path ?? "none named"}), using the 8 bit textures");
                return new Dictionary<SkyFace, VtfFile>();
            }

            loaded[face.Slot.Source] = vtf;
        }

        return loaded;
    }

    /// <summary>
    /// The factor for the HDR faces so the sky is as bright as its 8 bit version (<see cref="SkyFaces.HdrMatchGain"/>), 1 when
    /// a textured face has no 8 bit texture to compare with. The means are taken over the whole faces, untransformed:
    /// both versions of a face are the same picture, so a transform affects both the same way.
    /// </summary>
    private static float MatchHdrToLdr(string skyName, List<Face> faces, Dictionary<SkyFace, VtfFile> hdrTextures)
    {
        double ldrSum = 0, hdrSum = 0;
        long ldrCount = 0, hdrCount = 0;
        foreach (Face face in faces.Where(f => hdrTextures.ContainsKey(f.Slot.Source)))
        {
            if (face.Material.LdrTexture == null)
            {
                return 1f;
            }

            VtfFile ldr = SledgeImporter.LoadContentTexture(face.Content, face.Material.LdrTexture);
            if (ldr is null)
            {
                return 1f;
            }

            VtfImage ldrImage = ldr.GetBaseImage();
            (double lsum, long lcount) = SkyPixels.SumRgb(SkyPixels.FromSrgbBgra8ToLinear(ldrImage.GetBgra32Data(), 1f));
            ldrSum += lsum;
            ldrCount += lcount;

            VtfImage hdrImage = hdrTextures[face.Slot.Source].GetBaseImage();
            float[] hdr = hdrImage.Format == VtfImageFormat.Rgba16161616F
                ? SkyPixels.FromHalfRgba(hdrImage.Data, hdrImage.Width * hdrImage.Height)
                : SkyPixels.DecodeCompressedHdr(hdrImage.GetBgra32Data());
            (double hsum, long hcount) = SkyPixels.SumRgb(hdr);
            hdrSum += hsum;
            hdrCount += hcount;
        }

        if (ldrCount == 0 || hdrCount == 0)
        {
            return 1f;
        }

        double ldrMean = ldrSum / ldrCount;
        double hdrMean = hdrSum / hdrCount;
        float gain = SkyFaces.HdrMatchGain(ldrMean, hdrMean);
        ModLog.Info($"Sky {skyName}: mean {ldrMean:0.000} (8 bit) against {hdrMean:0.000} (HDR), HDR brightness factor {gain:0.00}" +
                    (gain > 1f ? " (the HDR textures are darker than the 8 bit ones, they were made for Source's automatic exposure)" : ""));
        return gain;
    }

    private static BitmapCube BuildHdrCube(List<Face> faces, Dictionary<SkyFace, VtfFile> textures, IImportProgress progress, float gain)
    {
        int size = SkyFaces.CubeSize(
            faces.Where(f => textures.ContainsKey(f.Slot.Source)).Select(f => EdgeOf(f, textures[f.Slot.Source])),
            MaxHdrCubeSize, SkyFaces.SolidCubeSize);

        return BuildCube(faces, size, face => BuildHdrFace(face, textures, size, gain), progress, "Building the HDR cubemap", as8Bit: false);
    }

    /// <summary>
    /// A cubemap, every face made by <paramref name="buildFace"/> (linear RGBA floats, <paramref name="size"/> squared), stored
    /// as linear half floats or, with <paramref name="as8Bit"/>, as 8 bit sRGB (what the engine's own cubemap creator makes).
    /// The faces are made one after the other and stored at once, so only one face is in floats (16 bytes a pixel) at a time:
    /// at 4096 pixels that is 268 MB for a face against 1.6 GB for all six. The pixel work of a face is parallel itself.
    /// The progress moves with every face (the textures part of the bar), so a long build is not a bar that stands still.
    /// Every face logs its mean and biggest value, to tell a dark texture from a dark import.
    /// </summary>
    private static BitmapCube BuildCube(List<Face> faces, int size, Func<Face, float[]> buildFace, IImportProgress progress, string what, bool as8Bit)
    {
        TextureFormat format = as8Bit ? TextureFormat.BGRA32 : TextureFormat.RGBAHalf;
        ColorProfile profile = as8Bit ? ColorProfile.sRGB : ColorProfile.Linear;
        var cube = new BitmapCube(size, size, format, false, profile);
        for (int index = 0; index < faces.Count; index++)
        {
            progress.Report(ImportPhases.Textures.Step(index, faces.Count), $"{what}, face {index + 1} of {faces.Count}");
            float[] pixels = buildFace(faces[index]);
            (float mean, float max) = SkyPixels.Describe(pixels);
            ModLog.Info($"Sky face {faces[index].Slot.Source}: linear mean {mean:0.000}, max {max:0.000} ({(as8Bit ? "8 bit sRGB" : "half float")} cubemap)");

            byte[] data = as8Bit ? SkyPixels.ToSrgbBgra8(pixels) : SkyPixels.ToHalfRgba(pixels);
            var bitmap = new Bitmap2D(data, size, size, format, false, profile, false, null);
            cube.FillFrom(bitmap, ToEngineFace(faces[index].Slot.Cube), false);
        }

        return cube;
    }

    private static float[] BuildHdrFace(Face face, Dictionary<SkyFace, VtfFile> textures, int size, float gain)
    {
        float[] pixels;
        if (textures.TryGetValue(face.Slot.Source, out VtfFile vtf))
        {
            VtfImage image = vtf.GetBaseImage();
            float[] source = image.Format == VtfImageFormat.Rgba16161616F
                ? SkyPixels.FromHalfRgba(image.Data, image.Width * image.Height)
                : SkyPixels.DecodeCompressedHdr(image.GetBgra32Data());

            if (MathF.Abs(gain - 1f) > float.Epsilon)
            {
                for (int i = 0; i + 3 < source.Length; i += 4)
                {
                    source[i] *= gain;
                    source[i + 1] *= gain;
                    source[i + 2] *= gain;
                }
            }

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

    private static BitmapCube BuildLdrCube(List<Face> faces, Dictionary<SkyFace, VtfFile> textures, IImportProgress progress)
    {
        int size = SkyFaces.CubeSize(
            faces.Where(f => textures.ContainsKey(f.Slot.Source)).Select(f => EdgeOf(f, textures[f.Slot.Source])),
            MaxCubeSize, SkyFaces.SolidCubeSize);

        // An 8 bit sky is shown at twice its texture so it matches the HDR version of the same sky (SkyFaces.LdrSkyBrightness).
        // A sky made only of solid colors is left as it is.
        float gain = textures.Count > 0 ? SkyFaces.LdrSkyBrightness : 1f;
        return BuildCube(faces, size, face => BuildLdrFace(face, textures, size, gain), progress, "Building the cubemap", ModSettings.SkyLdrAs8Bit);
    }

    private static float[] BuildLdrFace(Face face, Dictionary<SkyFace, VtfFile> textures, int size, float gain)
    {
        float[] pixels;
        if (textures.TryGetValue(face.Slot.Source, out VtfFile vtf))
        {
            VtfImage image = vtf.GetBaseImage();
            float[] source = SkyPixels.FromSrgbBgra8ToLinear(image.GetBgra32Data(), gain);

            UvScaleOffset transform = face.Material.TransformFor(image.Width, image.Height, SkyFaces.IsSide(face.Slot.Source));
            pixels = image.Width == size && image.Height == size && transform.Equals(UvScaleOffset.Identity)
                ? source
                : SkyPixels.Resample(source, image.Width, image.Height, size, transform);
        }
        else
        {
            pixels = SkyPixels.Solid(face.Material.SolidColor, size, linear: true, gain);
        }

        return SkyPixels.RotateQuarterTurns(pixels, size, face.Slot.QuarterTurns);
    }

    private static int EdgeOf(Face face, VtfFile vtf)
    {
        VtfImage image = vtf.GetBaseImage();
        return face.Material.EffectiveEdge(image.Width, image.Height, SkyFaces.IsSide(face.Slot.Source));
    }

    internal static BitmapCube.Face ToEngineFace(CubeFace face) => face switch
    {
        CubeFace.PosX => BitmapCube.Face.PosX,
        CubeFace.NegX => BitmapCube.Face.NegX,
        CubeFace.PosY => BitmapCube.Face.PosY,
        CubeFace.NegY => BitmapCube.Face.NegY,
        CubeFace.PosZ => BitmapCube.Face.PosZ,
        _ => BitmapCube.Face.NegZ,
    };
}
