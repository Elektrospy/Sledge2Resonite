using Sledge.Formats.Texture.Vtf;
using System;
using System.Linq;

namespace Sledge2Resonite.Utilities;

internal static class VtfFileExtensions
{
    /// <summary>
    /// A VTF stores its mipmaps in the image list; the last entry is the full resolution image.
    /// </summary>
    public static VtfImage GetBaseImage(this VtfFile vtf) => vtf.Images.Last();

    public static int GetMipmapLevelCount(this VtfFile vtf) =>
        vtf.Images.Select(image => image.Mipmap).Distinct().Count();

    public static int GetFrameCount(this VtfFile vtf) =>
        vtf.Images.Count / Math.Max(1, vtf.GetMipmapLevelCount());

    public static bool HasImageFlag(this VtfFile vtf, VtfImageFlag flag) => vtf.Header.Flags.HasFlag(flag);
}
