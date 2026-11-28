using System;

namespace Sledge2Resonite.Textures;

/// <summary>
/// How the frames of an animated texture are arranged in an atlas image: <see cref="Columns"/> x
/// <see cref="Rows"/> cells, filled left to right and then top to bottom, so frame 0 is the top left cell.
/// That is the order Resonite's <c>AtlasInfo</c> uses to look up a frame. The last row may be incomplete.
/// </summary>
internal readonly record struct AtlasLayout(int Columns, int Rows, int Frames)
{
    /// <summary>
    /// Largest width or height of an atlas, in pixels. Frames are wrapped into more rows once the atlas
    /// would get wider than this, so a long animation does not produce an unusably wide image.
    /// </summary>
    public const int MaxDimension = 8192;

    /// <summary>A single image, no atlas.</summary>
    public static AtlasLayout None => new(1, 1, 1);

    public bool IsAtlas => Frames > 1;

    /// <summary>
    /// Keeps all frames in one row as long as that fits into <paramref name="maxDimension"/>, otherwise wraps
    /// them into the fewest rows that fit, with the frames spread evenly over the columns.
    /// </summary>
    public static AtlasLayout For(int frames, int frameWidth, int frameHeight, int maxDimension = MaxDimension)
    {
        if (frames <= 1)
        {
            return None;
        }

        int maxColumns = Math.Max(1, maxDimension / Math.Max(1, frameWidth));
        int columns = Math.Min(frames, maxColumns);
        int rows = (frames + columns - 1) / columns;
        columns = (frames + rows - 1) / rows;
        return new AtlasLayout(columns, rows, frames);
    }

    public int AtlasWidth(int frameWidth) => Columns * frameWidth;

    public int AtlasHeight(int frameHeight) => Rows * frameHeight;

    /// <summary>Top left pixel of a frame inside the atlas.</summary>
    public (int X, int Y) CellOrigin(int frame, int frameWidth, int frameHeight) =>
        (frame % Columns * frameWidth, frame / Columns * frameHeight);
}
