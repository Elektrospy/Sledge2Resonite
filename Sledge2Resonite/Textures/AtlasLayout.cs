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
    /// How much the squareness of the atlas counts against the empty cells, from 0 (only waste matters) to 1
    /// (only squareness matters). A low value keeps the waste small and still avoids long strips: with 0.25 a prime
    /// number of frames takes a few empty cells in exchange for a compact atlas, but a count that divides evenly
    /// never gets empty cells for the sake of a slightly squarer shape.
    /// </summary>
    public const float DefaultSquarenessWeight = 0.25f;

    /// <summary>Number of cells that hold no frame.</summary>
    public int EmptyCells => (Columns * Rows) - Frames;

    /// <summary>
    /// Picks the grid for <paramref name="frames"/> frames of the given size by trying every number of columns.
    /// The atlas must fit into <paramref name="maxDimension"/> in both directions, and among the grids that fit the
    /// one with the lowest cost wins, where the cost is the share of empty cells plus the squareness weight times
    /// how far the atlas is from a square (<c>1 - shorter side / longer side</c>, in pixels, so non square frames
    /// are taken into account). Ties go to fewer empty cells, then to the wider atlas.
    /// </summary>
    /// <remarks>
    /// When no grid fits (a frame wider than the limit, or so many tall frames that even the best grid is too big),
    /// the grid that overflows the least is used, so the import still happens and only the importer warns.
    /// </remarks>
    public static AtlasLayout For(
        int frames, int frameWidth, int frameHeight, int maxDimension = MaxDimension,
        float squarenessWeight = DefaultSquarenessWeight)
    {
        if (frames <= 1)
        {
            return None;
        }

        long width = Math.Max(1, frameWidth);
        long height = Math.Max(1, frameHeight);
        double weight = Math.Min(1.0, Math.Max(0.0, squarenessWeight));

        AtlasLayout best = default;
        long bestOverflow = long.MaxValue;
        double bestCost = double.MaxValue;
        const double tolerance = 1e-9;

        for (int columns = 1; columns <= frames; columns++)
        {
            int rows = (frames + columns - 1) / columns;
            long atlasWidth = columns * width;
            long atlasHeight = rows * height;
            long overflow = Math.Max(0, atlasWidth - maxDimension) + Math.Max(0, atlasHeight - maxDimension);

            int empty = (columns * rows) - frames;
            double squareness = 1.0 - ((double)Math.Min(atlasWidth, atlasHeight) / Math.Max(atlasWidth, atlasHeight));
            double cost = ((double)empty / (columns * rows)) + (weight * squareness);

            bool better;
            if (overflow != bestOverflow)
            {
                better = overflow < bestOverflow;
            }
            else if (Math.Abs(cost - bestCost) > tolerance)
            {
                better = cost < bestCost;
            }
            else
            {
                // equal cost: fewer empty cells, then more columns (the loop goes up, so later means wider)
                better = empty <= best.EmptyCells;
            }

            if (better)
            {
                best = new AtlasLayout(columns, rows, frames);
                bestOverflow = overflow;
                bestCost = cost;
            }
        }

        return best;
    }

    /// <summary>
    /// The frame of a texture with <paramref name="sourceFrames"/> frames that fills cell <paramref name="cell"/> of
    /// this layout. All maps of a material share one scale and offset, so they all need the same grid even when their
    /// VTFs have a different number of frames: the frames are spread evenly over the cells, so a texture with more
    /// frames skips some, one with fewer repeats some, and a single image fills every cell. Matching is by position
    /// in the loop, so all maps stay in step.
    /// </summary>
    public int SourceFrame(int cell, int sourceFrames)
    {
        if (sourceFrames <= 1 || Frames <= 1)
        {
            return 0;
        }

        int clamped = Math.Min(Math.Max(cell, 0), Frames - 1);
        return (int)((long)clamped * sourceFrames / Frames);
    }

    public int AtlasWidth(int frameWidth) => Columns * frameWidth;

    public int AtlasHeight(int frameHeight) => Rows * frameHeight;

    /// <summary>Top left pixel of a frame inside the atlas.</summary>
    public (int X, int Y) CellOrigin(int frame, int frameWidth, int frameHeight) =>
        (frame % Columns * frameWidth, frame / Columns * frameHeight);

    /// <summary>
    /// The source frame of every cell that holds a frame (<see cref="SourceFrame"/>), for playing the animation as
    /// one texture per frame: entry <c>n</c> is the frame shown at step <c>n</c>. Entries repeat when the texture has
    /// fewer frames than the animation, so the caller saves each distinct value once.
    /// </summary>
    public int[] FrameSources(int sourceFrames)
    {
        var sources = new int[Math.Max(1, Frames)];
        for (int cell = 0; cell < sources.Length; cell++)
        {
            sources[cell] = SourceFrame(cell, sourceFrames);
        }

        return sources;
    }
}
