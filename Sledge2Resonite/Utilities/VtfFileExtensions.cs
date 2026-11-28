using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Textures;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Utilities;

internal static class VtfFileExtensions
{
    /// <summary>
    /// The full resolution image of the first frame. A VTF stores its images from the smallest mipmap to the
    /// largest, frame after frame, so the last image of the first frame is not the last image of the file when
    /// the texture is animated (that would be the last frame).
    /// </summary>
    public static VtfImage GetBaseImage(this VtfFile vtf) =>
        vtf.Images.LastOrDefault(image => image.Mipmap == 0 && image.Frame == 0) ?? vtf.Images.Last();

    /// <summary>The full resolution image of every frame, in frame order.</summary>
    public static List<VtfImage> GetBaseFrames(this VtfFile vtf) =>
        vtf.Images
            .Where(image => image.Mipmap == 0 && image.Face == 0 && image.Slice == 0)
            .OrderBy(image => image.Frame)
            .ToList();

    public static int GetMipmapLevelCount(this VtfFile vtf) =>
        vtf.Images.Select(image => image.Mipmap).Distinct().Count();

    public static int GetFrameCount(this VtfFile vtf) =>
        Math.Max(1, vtf.Images.Select(image => image.Frame).Distinct().Count());

    /// <summary>
    /// How the frames of this VTF are laid out in an atlas, or <see cref="AtlasLayout.None"/> for a single
    /// frame. Does not depend on mipmaps: textures without a mipmap chain (common for animated ones) are
    /// atlased like any other.
    /// </summary>
    public static AtlasLayout GetAtlasLayout(this VtfFile vtf)
    {
        List<VtfImage> frames = vtf.GetBaseFrames();
        return frames.Count <= 1 ? AtlasLayout.None : AtlasLayout.For(frames.Count, frames[0].Width, frames[0].Height);
    }

    public static bool HasImageFlag(this VtfFile vtf, VtfImageFlag flag) => vtf.Header.Flags.HasFlag(flag);
}
