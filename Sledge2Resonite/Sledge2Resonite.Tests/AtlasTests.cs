using Sledge2Resonite.Textures;

namespace Sledge2Resonite.Tests;

internal static class AtlasTests
{
    public static void Register()
    {
        TestRunner.Add("Atlas: one frame is no atlas", () =>
        {
            AtlasLayout layout = AtlasLayout.For(1, 64, 64);
            Assert.False(layout.IsAtlas);
            Assert.Equal(AtlasLayout.None, layout);
        });

        TestRunner.Add("Atlas: frames that fit stay in one row", () =>
        {
            AtlasLayout layout = AtlasLayout.For(16, 256, 256);
            Assert.Equal(16, layout.Columns, "columns");
            Assert.Equal(1, layout.Rows, "rows");
            Assert.Equal(4096, layout.AtlasWidth(256), "width");
        });

        TestRunner.Add("Atlas: a long animation wraps into rows", () =>
        {
            // 64 frames of 512 px would be 32768 px wide in one row
            AtlasLayout layout = AtlasLayout.For(64, 512, 512);
            Assert.True(layout.AtlasWidth(512) <= AtlasLayout.MaxDimension, "width");
            Assert.True(layout.Columns * layout.Rows >= 64, "all frames have a cell");
            Assert.Equal(64, layout.Frames, "frames");
            Assert.Equal(16, layout.Columns, "columns");
            Assert.Equal(4, layout.Rows, "rows");
        });

        TestRunner.Add("Atlas: wrapped frames are spread evenly and an incomplete last row is allowed", () =>
        {
            // at most 4 columns fit; 10 frames need 3 rows, which 4 columns fill with 2 cells to spare
            AtlasLayout layout = AtlasLayout.For(10, 2048, 64, maxDimension: 8192);
            Assert.Equal(4, layout.Columns, "columns");
            Assert.Equal(3, layout.Rows, "rows");

            // 9 frames: 3 rows of 3 instead of 4 + 4 + 1
            AtlasLayout even = AtlasLayout.For(9, 2048, 64, maxDimension: 8192);
            Assert.Equal(3, even.Columns, "even columns");
            Assert.Equal(3, even.Rows, "even rows");
        });

        TestRunner.Add("Atlas: a frame wider than the limit still gets one column", () =>
        {
            AtlasLayout layout = AtlasLayout.For(3, 10000, 16);
            Assert.Equal(1, layout.Columns, "columns");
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
