namespace Sledge2Resonite.Importing;

/// <summary>
/// The layout of a Source color correction LUT (*.raw): 32 slices of 32x32 RGB pixels, stored one after
/// another. That is a 32x1024 image, and also exactly the memory layout of a 32x32x32 volume texture
/// (rows within a slice, slices in depth order), so the file can be used as the volume's data as it is.
/// </summary>
internal static class LutLayout
{
    public const int SliceSize = 32;
    public const int BytesPerPixel = 3;

    public const int RawWidth = SliceSize;
    public const int RawHeight = SliceSize * SliceSize;

    public const int ExpectedByteCount = RawWidth * RawHeight * BytesPerPixel;

    public static bool IsValidLength(long length) => length == ExpectedByteCount;
}
