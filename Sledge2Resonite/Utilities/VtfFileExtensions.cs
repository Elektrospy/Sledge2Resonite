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

    public static int GetFaceCount(this VtfFile vtf) => Math.Max(1, vtf.Images.Select(image => image.Face).Distinct().Count());

    public static int GetSliceCount(this VtfFile vtf) => Math.Max(1, vtf.Images.Select(image => image.Slice).Distinct().Count());

    /// <summary>One image, a cubemap or a volume texture.</summary>
    public static VtfKind GetKind(this VtfFile vtf) => HdrPixels.Classify(vtf.GetFaceCount(), vtf.GetSliceCount());

    /// <summary>The full resolution image of every face of the first frame, in face order (right, left, back, front, up, down, and the sphere map of old files).</summary>
    public static List<VtfImage> GetBaseFaces(this VtfFile vtf) =>
        vtf.Images
            .Where(image => image.Mipmap == 0 && image.Frame == 0 && image.Slice == 0)
            .OrderBy(image => image.Face)
            .ToList();

    /// <summary>The full resolution image of every slice of a volume texture, front to back.</summary>
    public static List<VtfImage> GetBaseSlices(this VtfFile vtf) =>
        vtf.Images
            .Where(image => image.Mipmap == 0 && image.Frame == 0 && image.Face == 0)
            .OrderBy(image => image.Slice)
            .ToList();

    /// <summary>
    /// Whether the image is high dynamic range, and how its pixels are laid out. Compressed HDR is plain BGRA8888, it
    /// is only known by the name of the file (see <see cref="HdrPixels.NameMarksHdr"/>).
    /// </summary>
    public static bool TryGetHdrFormat(this VtfImage image, string textureName, out HdrFormat format)
    {
        switch (image.Format)
        {
            case VtfImageFormat.Rgba16161616F:
                format = HdrFormat.Half4;
                return true;
            case VtfImageFormat.Rgba16161616:
                format = HdrFormat.UShort4;
                return true;
            case VtfImageFormat.R32F:
                format = HdrFormat.Float1;
                return true;
            case VtfImageFormat.Rgb323232F:
                format = HdrFormat.Float3;
                return true;
            case VtfImageFormat.Rgba32323232F:
                format = HdrFormat.Float4;
                return true;
            case VtfImageFormat.Bgra8888 when HdrPixels.NameMarksHdr(textureName):
                format = HdrFormat.CompressedBgra8;
                return true;
            default:
                format = default;
                return false;
        }
    }

    /// <summary>The linear RGBA floats of a high dynamic range image, see <see cref="HdrPixels.Decode"/>.</summary>
    public static float[] DecodeHdr(this VtfImage image, HdrFormat format) =>
        HdrPixels.Decode(format, format == HdrFormat.CompressedBgra8 ? image.GetBgra32Data() : image.Data, image.Width, image.Height);

    public static bool HasImageFlag(this VtfFile vtf, VtfImageFlag flag) => vtf.Header.Flags.HasFlag(flag);
}
