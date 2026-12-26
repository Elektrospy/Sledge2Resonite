using System;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Particles.Plan;

/// <summary>
/// Lays the frames of a sheet that fits no grid (frames of different sizes or places) out in equal cells, which is all
/// Resonite's TextureSheetAnimator can play. Every frame is stretched to the cell, as Source stretches it to the sprite.
/// Contains no engine types so it can be unit tested.
/// </summary>
internal static class SheetRepack
{
    private const int MaxSide = 4096;
    private const int MaxRowColumns = 32;

    /// <summary>
    /// Plans the grid. Several animations get a row each, so the animator can pick a random one; shorter ones repeat
    /// frames to fill their row. Otherwise the frames follow each other. <see cref="SpriteSheet.Sources"/> holds the
    /// rectangle (left, top, right, bottom) shown in each cell, null for an empty cell.
    /// </summary>
    public static SpriteSheet Plan(IReadOnlyList<(int Number, bool Clamp, List<float[]> Frames)> sequences)
    {
        if (sequences.SelectMany(s => s.Frames).Any(r => !(r[0] >= 0f && r[1] >= 0f && r[2] <= 1.001f && r[3] <= 1.001f && r[2] > r[0] && r[3] > r[1])))
        {
            return null;
        }

        int longest = sequences.Max(s => s.Frames.Count);
        var sources = new List<float[]>();
        var result = new List<SheetSequence>();
        int columns, rows;

        if (sequences.Count > 1 && longest > 1)
        {
            columns = Math.Min(longest, MaxRowColumns);
            rows = sequences.Count;
            foreach ((int number, bool clamp, List<float[]> frames) in sequences)
            {
                result.Add(new SheetSequence(number, clamp, Enumerable.Range(sources.Count, columns).ToArray()));
                sources.AddRange(Enumerable.Range(0, columns).Select(i => frames[i * frames.Count / columns]));
            }
        }
        else
        {
            foreach ((int number, bool clamp, List<float[]> frames) in sequences)
            {
                result.Add(new SheetSequence(number, clamp, Enumerable.Range(sources.Count, frames.Count).ToArray()));
                sources.AddRange(frames);
            }

            columns = (int)MathF.Ceiling(MathF.Sqrt(sources.Count));
            rows = (sources.Count + columns - 1) / columns;
            sources.AddRange(Enumerable.Repeat<float[]>(null, (columns * rows) - sources.Count));
        }

        return new SpriteSheet(columns, rows, result) { Sources = sources };
    }

    /// <summary>Turns an image a quarter clockwise; the result is <paramref name="height"/> wide.</summary>
    public static byte[] Turn(byte[] bgra, int width, int height)
    {
        var turned = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Buffer.BlockCopy(bgra, ((y * width) + x) * 4, turned, ((x * height) + height - 1 - y) * 4, 4);
            }
        }

        return turned;
    }

    /// <summary>Copies the frames of <paramref name="bgra"/> into the cells. The row order of the image is kept.</summary>
    public static byte[] Copy(byte[] bgra, int width, int height, SpriteSheet sheet, out int atlasWidth, out int atlasHeight)
    {
        var boxes = sheet.Sources.Select(r => r == null ? default : (
            X: (int)MathF.Floor((r[0] * width) + 0.01f),
            Y: (int)MathF.Floor((r[1] * height) + 0.01f),
            W: Math.Max(1, (int)MathF.Ceiling((r[2] * width) - 0.01f) - (int)MathF.Floor((r[0] * width) + 0.01f)),
            H: Math.Max(1, (int)MathF.Ceiling((r[3] * height) - 0.01f) - (int)MathF.Floor((r[1] * height) + 0.01f)))).ToArray();

        int cellWidth = Math.Min(boxes.Max(b => b.W), MaxSide / sheet.Columns);
        int cellHeight = Math.Min(boxes.Max(b => b.H), MaxSide / sheet.Rows);
        atlasWidth = cellWidth * sheet.Columns;
        atlasHeight = cellHeight * sheet.Rows;
        var atlas = new byte[atlasWidth * atlasHeight * 4];

        for (int cell = 0; cell < boxes.Length; cell++)
        {
            var box = boxes[cell];
            if (sheet.Sources[cell] == null)
            {
                continue;
            }

            int left = cell % sheet.Columns * cellWidth, top = cell / sheet.Columns * cellHeight;
            for (int y = 0; y < cellHeight; y++)
            {
                int fromY = Math.Min(box.Y + (int)((y + 0.5f) * box.H / cellHeight), height - 1);
                for (int x = 0; x < cellWidth; x++)
                {
                    int fromX = Math.Min(box.X + (int)((x + 0.5f) * box.W / cellWidth), width - 1);
                    Buffer.BlockCopy(bgra, ((fromY * width) + fromX) * 4, atlas, (((top + y) * atlasWidth) + left + x) * 4, 4);
                }
            }
        }

        return atlas;
    }
}
