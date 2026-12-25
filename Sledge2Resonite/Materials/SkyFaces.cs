using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Sledge2Resonite.Materials;

/// <summary>The six faces of a Source skybox, named after the two letter suffix of its material files.</summary>
internal enum SkyFace
{
    /// <summary>"rt", right.</summary>
    Right,

    /// <summary>"lf", left.</summary>
    Left,

    /// <summary>"up", top.</summary>
    Up,

    /// <summary>"dn", bottom.</summary>
    Down,

    /// <summary>"ft", front.</summary>
    Front,

    /// <summary>"bk", back.</summary>
    Back,
}

/// <summary>The faces of a cubemap in the order the engine stores them (BitmapCube's constructor takes them like this).</summary>
internal enum CubeFace
{
    PosX,
    NegX,
    PosY,
    NegY,
    PosZ,
    NegZ,
}

/// <summary>One face of a skybox and what has to be done to its image to sit in the Resonite cubemap.</summary>
/// <summary>Maps a Source face to a cubemap face and specifies its clockwise rotation in quarter turns (0 to 3).</summary>
internal readonly record struct SkyFaceSlot(SkyFace Source, CubeFace Cube, int QuarterTurns);

/// <summary>A complete skybox found among dropped files: the six material files of one sky.</summary>
/// <param name="Name">The sky name without the face suffix ("sky_day01_01").</param>
/// <param name="Faces">The path of the material file of every face.</param>
internal sealed record SkySet(string Name, IReadOnlyDictionary<SkyFace, string> Faces)
{
    /// <summary>The "_hdr" skies are made for high dynamic range, which the importer decodes at 8 bit only for now.</summary>
    public bool IsHdr => Name.EndsWith("hdr", StringComparison.OrdinalIgnoreCase);
}

/// <summary>One thing a batch import makes: a single dropped file, or a whole sky of six material files.</summary>
/// <param name="Path">The file, null for a sky.</param>
/// <param name="Sky">The sky, null for a single file.</param>
internal sealed record BatchItem(string Path, SkySet Sky)
{
    /// <summary>A name for the progress display.</summary>
    public string DisplayName => Sky != null ? "sky " + Sky.Name : System.IO.Path.GetFileName(Path);
}

/// <summary>
/// The rules for skyboxes, without engine types so they can be unit tested. Source stores a sky as six
/// materials (<c>sky_day01_01bk.vmt</c>, <c>...dn</c>, <c>...ft</c>, <c>...lf</c>, <c>...rt</c>, <c>...up</c>), Resonite
/// wants one cubemap. A batch import finds the complete sets by file name and imports each as one sky.
/// </summary>
internal static class SkyFaces
{
    private static readonly (string Suffix, SkyFace Face)[] Suffixes =
    {
        ("rt", SkyFace.Right), ("lf", SkyFace.Left), ("up", SkyFace.Up),
        ("dn", SkyFace.Down), ("ft", SkyFace.Front), ("bk", SkyFace.Back),
    };

    /// <summary>
    /// Splits a material name into the sky name and the face ("sky_day01_01bk" gives "sky_day01_01" and
    /// <see cref="SkyFace.Back"/>). Case does not matter. False when the name does not end with a face suffix or
    /// has nothing in front of it.
    /// </summary>
    public static bool TryParseName(string materialName, out string skyName, out SkyFace face)
    {
        skyName = null;
        face = default;

        if (string.IsNullOrWhiteSpace(materialName) || materialName.Length <= 2)
        {
            return false;
        }

        string suffix = materialName[^2..];
        foreach ((string candidate, SkyFace value) in Suffixes)
        {
            if (string.Equals(suffix, candidate, StringComparison.OrdinalIgnoreCase))
            {
                skyName = materialName[..^2];
                face = value;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Finds the complete skies among <paramref name="paths"/>: files of the same folder with the same sky name
    /// and all six faces (when a face appears twice the first path is kept). Only the given extension counts.
    /// The sets come in the order of their first file and each keeps the path it was found by.
    /// </summary>
    /// <param name="paths">The dropped files.</param>
    /// <param name="usedPaths">The files that belong to a returned set, so the caller can leave them out of the rest.</param>
    public static IReadOnlyList<SkySet> FindSets(IEnumerable<string> paths, out ISet<string> usedPaths, string extension = ".vmt")
    {
        var groups = new List<(string Key, string Name, Dictionary<SkyFace, string> Faces)>();
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (string path in paths)
        {
            if (!string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!TryParseName(Path.GetFileNameWithoutExtension(path), out string skyName, out SkyFace face))
            {
                continue;
            }

            string key = (Path.GetDirectoryName(path) ?? string.Empty) + "|" + skyName;
            if (!index.TryGetValue(key, out int position))
            {
                position = groups.Count;
                index[key] = position;
                groups.Add((key, skyName, new Dictionary<SkyFace, string>()));
            }

            groups[position].Faces.TryAdd(face, path);
        }

        var sets = new List<SkySet>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string _, string name, Dictionary<SkyFace, string> faces) in groups)
        {
            if (faces.Count != Suffixes.Length)
            {
                continue;
            }

            sets.Add(new SkySet(name, faces));
            used.UnionWith(faces.Values);
        }

        usedPaths = used;
        return sets;
    }

    /// <summary>
    /// What a batch import makes of the dropped files, in drop order: every file is one item, except that the six
    /// files of a complete sky are one item, placed where the first of them was dropped.
    /// </summary>
    public static IReadOnlyList<BatchItem> Plan(IEnumerable<string> paths)
    {
        List<string> files = paths.ToList();
        IReadOnlyList<SkySet> skies = FindSets(files, out ISet<string> skyFiles);
        var setOf = new Dictionary<string, SkySet>(StringComparer.OrdinalIgnoreCase);
        foreach (SkySet sky in skies)
        {
            foreach (string path in sky.Faces.Values)
            {
                setOf[path] = sky;
            }
        }

        var items = new List<BatchItem>();
        var emitted = new HashSet<SkySet>();
        foreach (string path in files)
        {
            if (!skyFiles.Contains(path))
            {
                items.Add(new BatchItem(path, null));
            }
            else if (setOf.TryGetValue(path, out SkySet sky) && emitted.Add(sky))
            {
                items.Add(new BatchItem(null, sky));
            }
        }

        return items;
    }

    /// <summary>
    /// How each Source face is placed in the cubemap. Source's front, back, left and right become Resonite's
    /// +Z, -Z, +X and -X (left and right are swapped against what the names suggest, as in Unity's six sided skybox, and
    /// as a sky imported in game showed), up and down +Y and -Y. Source skies are stored for a Z up world and the top and bottom
    /// images are turned a quarter relative to the sides, so those two take their rotation as parameters.
    /// The defaults are from reading other converters, not from a test in game; the settings
    /// <c>skyUpQuarterTurns</c> and <c>skyDownQuarterTurns</c> let a user correct them without a rebuild.
    /// </summary>
    /// <param name="upQuarterTurns">Clockwise quarter turns of the "up" image, any integer (taken modulo 4).</param>
    /// <param name="downQuarterTurns">Clockwise quarter turns of the "dn" image, any integer (taken modulo 4).</param>
    public static IReadOnlyList<SkyFaceSlot> Layout(int upQuarterTurns, int downQuarterTurns) =>
        [
            new SkyFaceSlot(SkyFace.Right, CubeFace.NegX, 0),
            new SkyFaceSlot(SkyFace.Left, CubeFace.PosX, 0),
            new SkyFaceSlot(SkyFace.Up, CubeFace.PosY, Normalize(upQuarterTurns)),
            new SkyFaceSlot(SkyFace.Down, CubeFace.NegY, Normalize(downQuarterTurns)),
            new SkyFaceSlot(SkyFace.Front, CubeFace.PosZ, 0),
            new SkyFaceSlot(SkyFace.Back, CubeFace.NegZ, 0),
        ];

    /// <summary>
    /// The color of a sky face that has no texture, as RGB bytes: its "$color" (an unlit material without a texture
    /// is drawn in that color), white when it has none. Some skies use black faces this way.
    /// </summary>
    public static byte[] SolidColor(Valve.Vmt material)
    {
        float[] color = material.GetUnitVector("$color", 3) ?? new[] { 1f, 1f, 1f };
        return color.Select(c => (byte)Math.Round(Math.Clamp(c, 0f, 1f) * 255f)).ToArray();
    }

    /// <summary>
    /// The "$color" of a textured face as a tint, white when it has none. Values above 1 are kept on purpose
    /// (Source skies use 1.2 to brighten, and Resonite shows overdriven colors as bloom); negatives become 0.
    /// </summary>
    public static float[] TextureTint(Valve.Vmt material)
    {
        float[] color = material.GetUnitVector("$color", 3) ?? new[] { 1f, 1f, 1f };
        return color.Select(c => Math.Max(0f, c)).ToArray();
    }

    /// <summary>
    /// The one tint of the sky material for the tints of its textured faces: the first one, since the material has a
    /// single tint. <paramref name="differs"/> says that the faces did not agree, so the caller can log it.
    /// White when there are none.
    /// </summary>
    public static float[] CommonTint(IReadOnlyList<float[]> tints, out bool differs)
    {
        differs = false;
        if (tints.Count == 0)
        {
            return new[] { 1f, 1f, 1f };
        }

        foreach (float[] tint in tints)
        {
            differs |= !tint.SequenceEqual(tints[0]);
        }

        return tints[0];
    }

    /// <summary>
    /// The tint times the user's brightness setting. A factor that is not a finite number above 0 changes nothing
    /// (a broken setting must not turn the sky black), values above 1 overdrive on purpose.
    /// </summary>
    public static float[] ApplyBrightness(float[] tint, float brightness)
    {
        float factor = float.IsFinite(brightness) && brightness > 0f ? brightness : 1f;
        return tint.Select(c => c * factor).ToArray();
    }

    /// <summary>The four faces around the horizon (not the top and the bottom).</summary>
    /// <summary>
    /// Whether a sky is built from its HDR textures: it has a textured face, every textured face names an HDR texture and
    /// that many were loaded (<paramref name="loadedHdrTextures"/>, 0 when HDR is off). Otherwise the 8 bit sky is built.
    /// </summary>
    public static bool UsesHdr(IEnumerable<SkyFaceMaterial> faces, int loadedHdrTextures)
    {
        List<SkyFaceMaterial> textured = faces.Where(f => f.HasTexture).ToList();
        return textured.Count > 0 && textured.All(f => f.HdrTexture != null) && loadedHdrTextures == textured.Count;
    }

    public static bool IsSide(SkyFace face) => face is SkyFace.Front or SkyFace.Back or SkyFace.Left or SkyFace.Right;

    /// <summary>
    /// The brightness factor of an 8 bit (LDR) sky over its texture. Measured on Valve's own <c>sky_day01_01</c> (its
    /// 8 bit and its HDR faces are the same picture): the HDR faces decode to exactly twice the 8 bit faces in linear light,
    /// in every row of every face (correlation 1.000, ratio 2.0 to 2.04). Source's LDR path has an overbright factor of 2 for
    /// the same reason, so an 8 bit sky is shown at twice its texture and both kinds of sky then look the same in Resonite.
    /// Applied on top of the <c>skyBrightness</c> setting.
    /// </summary>
    public const float LdrSkyBrightness = 2f;

    /// <summary>
    /// The factor that brings a compressed HDR sky to the brightness of the 8 bit version of the same sky, for a sky that
    /// has both. The two are one picture, but the HDR one is authored for Source's automatic exposure, which Resonite does
    /// not have: the faces of <c>inboundsky</c> decode to about a quarter of the 8 bit sky (mean 0.09 to 0.23 against 0.19
    /// to 0.44 in linear light before the factor of 2), a dull sky with no highlights at all. <paramref name="ldrMean"/> is
    /// the mean linear value of the 8 bit faces (before <see cref="LdrSkyBrightness"/>), <paramref name="hdrMean"/> the
    /// mean of the decoded HDR faces. The HDR sky is only ever brightened, and left alone when it is within 25 % of the
    /// target (<c>sky_day01_01</c> matches to 2 %), so real highlights are kept and the sky is never dimmed.
    /// Returns 1 when either mean is not usable.
    /// </summary>
    public static float HdrMatchGain(double ldrMean, double hdrMean)
    {
        if (!double.IsFinite(ldrMean) || !double.IsFinite(hdrMean) || ldrMean <= 1e-6 || hdrMean <= 1e-6)
        {
            return 1f;
        }

        double ratio = ldrMean * LdrSkyBrightness / hdrMean;
        return ratio <= 1.25 ? 1f : (float)Math.Min(ratio, MaxHdrMatchGain);
    }

    /// <summary>The biggest factor <see cref="HdrMatchGain"/> returns.</summary>
    public const float MaxHdrMatchGain = 16f;

    /// <summary>The cube edge used when no face has a texture, so every face is a solid color.</summary>
    public const int SolidCubeSize = 16;

    /// <summary>Default quarter turns of the "up" image.</summary>
    public const int DefaultUpQuarterTurns = 1;

    /// <summary>Default quarter turns of the "dn" image.</summary>
    public const int DefaultDownQuarterTurns = 3;

    /// <summary>
    /// The edge of the cubemap: the biggest edge of the face images, rounded up to a power of two
    /// (cubemaps want one), and at most <paramref name="maxSize"/>. Never below 1. <paramref name="whenNone"/> is the edge when no face has a texture.
    /// </summary>
    public static int CubeSize(IEnumerable<int> faceEdges, int maxSize = 4096, int whenNone = 1)
    {
        List<int> edges = faceEdges.ToList();
        if (edges.Count == 0)
        {
            return Math.Max(1, whenNone);
        }

        int biggest = edges.Max();
        int size = 1;
        while (size < biggest && size < maxSize)
        {
            size <<= 1;
        }

        return Math.Max(1, Math.Min(size, maxSize));
    }

    private static int Normalize(int quarterTurns) => ((quarterTurns % 4) + 4) % 4;
}
