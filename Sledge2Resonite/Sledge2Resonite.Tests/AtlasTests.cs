using Sledge2Resonite.Textures;
using System.Linq;

namespace Sledge2Resonite.Tests;

internal static class AtlasTests
{
    private const string ColumnsLabel = "columns";

    public static void Register()
    {
        TestRunner.Add("Atlas: 128 frames of 256 px use a 12 x 11 grid, 4 cells are empty and the frame count stays 128", () =>
        {
            // The animation components get Frames (GridFrames of AtlasInfo, Repeat of TimeIntDriver), never columns * rows.
            AtlasLayout layout = AtlasLayout.For(128, 256, 256);

            Assert.Equal(12, layout.Columns);
            Assert.Equal(11, layout.Rows);
            Assert.Equal(128, layout.Frames, "frames the animation plays");
            Assert.Equal(4, layout.EmptyCells);
            Assert.Equal(132, layout.Columns * layout.Rows, "cells, not what the animation counts");
        });

        TestRunner.Add("Atlas: frame sources list the frame of every step, spread like SourceFrame", () =>
        {
            AtlasLayout layout = AtlasLayout.For(128, 256, 256);

            int[] same = layout.FrameSources(128);
            Assert.Equal(128, same.Length, "one entry per step, not per cell");
            Assert.True(same.SequenceEqual(Enumerable.Range(0, 128)), "a texture with the animation's frames plays them in order");

            int[] fewer = layout.FrameSources(32);
            Assert.Equal(128, fewer.Length);
            Assert.Equal(32, fewer.Distinct().Count(), "a shorter texture repeats its frames, each is saved once");
            Assert.Equal(0, fewer[0]);
            Assert.Equal(31, fewer[127]);

            Assert.True(layout.FrameSources(1).All(frame => frame == 0), "a single image is every step");
        });

                TestRunner.Add("Atlas: one frame is no atlas", () =>
        {
            AtlasLayout layout = AtlasLayout.For(1, 64, 64);
            Assert.False(layout.IsAtlas);
            Assert.Equal(AtlasLayout.None, layout);
        });

        TestRunner.Add("Atlas: frames that divide evenly form a square grid", () =>
        {
            AtlasLayout layout = AtlasLayout.For(16, 256, 256);
            Assert.Equal(4, layout.Columns, ColumnsLabel);
            Assert.Equal(4, layout.Rows, "rows");
            Assert.Equal(0, layout.EmptyCells, "empty");
        });

        TestRunner.Add("Atlas: a long animation becomes a compact atlas instead of a strip", () =>
        {
            // 64 frames of 512 px: 16 x 4 would be 8192 x 2048, 8 x 8 is 4096 x 4096 without waste
            AtlasLayout layout = AtlasLayout.For(64, 512, 512);
            Assert.Equal(8, layout.Columns, ColumnsLabel);
            Assert.Equal(8, layout.Rows, "rows");
        });

        TestRunner.Add("Atlas: frames that are not square give a squarish atlas in pixels", () =>
        {
            // 8 frames of 256 x 64: 1 x 8 is 256 x 512, 2 x 4 is 512 x 256, 4 x 2 is 1024 x 128; wider wins the tie
            AtlasLayout layout = AtlasLayout.For(8, 256, 64);
            Assert.Equal(2, layout.Columns, ColumnsLabel);
            Assert.Equal(4, layout.Rows, "rows");
        });

        TestRunner.Add("Atlas: a prime number of frames trades a few empty cells for a compact atlas", () =>
        {
            AtlasLayout layout = AtlasLayout.For(17, 64, 64);
            Assert.True(layout.EmptyCells <= 3, "little waste");
            Assert.True(layout.Columns <= 8 && layout.Rows >= 2, "no strip");
        });

        TestRunner.Add("Atlas: squareness weight 0 only minimises the waste, 1 only the shape", () =>
        {
            AtlasLayout wasteOnly = AtlasLayout.For(17, 64, 64, squarenessWeight: 0f);
            Assert.Equal(0, wasteOnly.EmptyCells, "no waste");
            AtlasLayout shapeOnly = AtlasLayout.For(17, 64, 64, squarenessWeight: 1f);
            Assert.Equal(5, shapeOnly.Columns, ColumnsLabel);
            Assert.Equal(4, shapeOnly.Rows, "rows");
        });

        TestRunner.Add("Atlas: both directions stay within the limit when a grid can fit", () =>
        {
            // wide frames: only 4 columns fit, and 10 frames fit into a 8192 high atlas at any grid
            AtlasLayout layout = AtlasLayout.For(10, 2048, 64, maxDimension: 8192);
            Assert.True(layout.AtlasWidth(2048) <= 8192, "width");
            Assert.True(layout.AtlasHeight(64) <= 8192, "height");
            // tall frames must not end up in one overly tall column
            AtlasLayout tall = AtlasLayout.For(20, 64, 1024, maxDimension: 8192);
            Assert.True(tall.AtlasHeight(1024) <= 8192, "tall height");
            Assert.True(tall.AtlasWidth(64) <= 8192, "tall width");
        });

        TestRunner.Add("Atlas: every frame count gets a valid layout that respects the limit when possible", () =>
        {
            int[][] sizes = { new[] { 64, 64 }, new[] { 256, 256 }, new[] { 512, 128 }, new[] { 32, 512 }, new[] { 128, 128 } };
            foreach (int[] size in sizes)
            {
                for (int frames = 2; frames <= 300; frames++)
                {
                    AtlasLayout layout = AtlasLayout.For(frames, size[0], size[1]);
                    string what = $"{frames} frames of {size[0]}x{size[1]}";
                    Assert.Equal(frames, layout.Frames, what + " frames");
                    Assert.True(layout.Columns * layout.Rows >= frames, what + " has a cell for every frame");
                    Assert.True(layout.EmptyCells < layout.Columns, what + " has no empty row");
                    Assert.True(layout.AtlasWidth(size[0]) <= AtlasLayout.MaxDimension, what + " width");
                    Assert.True(layout.AtlasHeight(size[1]) <= AtlasLayout.MaxDimension, what + " height");
                }
            }
        });

        TestRunner.Add("Atlas: the chosen layout is never costlier than a plain strip", () =>
        {
            for (int frames = 2; frames <= 200; frames++)
            {
                AtlasLayout layout = AtlasLayout.For(frames, 128, 128);
                double Cost(int columns)
                {
                    int rows = (frames + columns - 1) / columns;
                    double w = columns * 128.0;
                    double h = rows * 128.0;
                    return (double)(columns * rows - frames) / (columns * rows)
                        + AtlasLayout.DefaultSquarenessWeight * (1 - System.Math.Min(w, h) / System.Math.Max(w, h));
                }

                Assert.True(Cost(layout.Columns) <= Cost(frames) + 1e-9, $"{frames} frames beats the strip");
            }
        });

        TestRunner.Add("Atlas: a map with the same number of frames fills each cell with its own frame", () =>
        {
            var layout = new AtlasLayout(6, 10, 60);
            for (int cell = 0; cell < 60; cell++)
            {
                Assert.Equal(cell, layout.SourceFrame(cell, 60), $"cell {cell}");
            }
        });

        TestRunner.Add("Atlas: a map with more frames skips some, evenly, and stays inside its frames", () =>
        {
            // 90 frames on a 60 cell grid, e.g. a normal map with 90 frames under an albedo with 60
            var layout = new AtlasLayout(6, 10, 60);
            Assert.Equal(0, layout.SourceFrame(0, 90), "first");
            Assert.Equal(1, layout.SourceFrame(1, 90), "second");
            Assert.Equal(3, layout.SourceFrame(2, 90), "third");
            Assert.Equal(88, layout.SourceFrame(59, 90), "last");
            for (int cell = 0; cell < 60; cell++)
            {
                Assert.True(layout.SourceFrame(cell, 90) < 90, "in range");
                Assert.True(cell == 0 || layout.SourceFrame(cell, 90) > layout.SourceFrame(cell - 1, 90), "moves forward");
            }
        });

        TestRunner.Add("Atlas: a map with fewer frames repeats them and a single image fills every cell", () =>
        {
            var layout = new AtlasLayout(4, 3, 10);
            Assert.Equal(0, layout.SourceFrame(0, 5), "first");
            Assert.Equal(0, layout.SourceFrame(1, 5), "repeated");
            Assert.Equal(4, layout.SourceFrame(9, 5), "last");
            for (int cell = 0; cell < 10; cell++)
            {
                Assert.Equal(0, layout.SourceFrame(cell, 1), "single image");
            }
        });

        TestRunner.Add("Atlas: SourceFrame tolerates cells outside the grid", () =>
        {
            var layout = new AtlasLayout(2, 2, 4);
            Assert.Equal(0, layout.SourceFrame(-3, 4), "below");
            Assert.Equal(3, layout.SourceFrame(99, 4), "above");
        });

        TestRunner.Add("Atlas: a frame wider than the limit still gets one column", () =>
        {
            AtlasLayout layout = AtlasLayout.For(3, 10000, 16);
            Assert.Equal(1, layout.Columns, ColumnsLabel);
            Assert.Equal(3, layout.Rows, "rows");
        });

        TestRunner.Add("Atlas: frames are placed left to right, top to bottom", () =>
        {
            var layout = new AtlasLayout(4, 3, 10);
            Assert.Equal((0, 0), layout.CellOrigin(0, 32, 16), "frame 0");
            Assert.Equal((96, 0), layout.CellOrigin(3, 32, 16), "frame 3");
            Assert.Equal((0, 16), layout.CellOrigin(4, 32, 16), "frame 4");
            Assert.Equal((32, 32), layout.CellOrigin(9, 32, 16), "frame 9");
        });
    }
}
