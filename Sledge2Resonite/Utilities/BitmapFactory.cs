using Elements.Assets;
using Renderite.Shared;

namespace Sledge2Resonite.Utilities;

internal static class BitmapFactory
{
    public static Bitmap2D CreateBgra32(
        byte[] data, int width, int height, ColorProfile profile, bool generateMipmaps = false, string originalFormat = null)
    {
        if (originalFormat == null)
        {
            return new Bitmap2D(data, width, height, TextureFormat.BGRA32, generateMipmaps, profile, false);
        }

        return new Bitmap2D(data, width, height, TextureFormat.BGRA32, generateMipmaps, profile, false, originalFormat);
    }
}
