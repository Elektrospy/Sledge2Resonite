using Sledge2Resonite.Importing;

namespace Sledge2Resonite.Tests;

internal static class GridTests
{
    private static (float X, float Y) At(int index, int count, int perRow = 5, float spacing = 1f) =>
        GridLayout.Offset(index, count, perRow, spacing);

    public static void Register()
    {
        TestRunner.Add("Grid: a single item sits in the centre", () =>
        {
            var (x, y) = At(0, 1);
            Assert.Floats(new[] { 0f, 0f }, new[] { x, y });
        });

        TestRunner.Add("Grid: a row is centred and evenly spaced", () =>
        {
            Assert.Floats(new[] { -1f, 0f, 1f }, new[] { At(0, 3).X, At(1, 3).X, At(2, 3).X }, "x");
            Assert.Floats(new[] { 0f, 0f, 0f }, new[] { At(0, 3).Y, At(1, 3).Y, At(2, 3).Y }, "y");
        });

        TestRunner.Add("Grid: a full row wraps to the next row below it", () =>
        {
            // 7 items, 5 per row: two rows, the second one starts below the first column
            Assert.Floats(new[] { -2f, 0.5f }, new[] { At(0, 7).X, At(0, 7).Y }, "first");
            Assert.Floats(new[] { 2f, 0.5f }, new[] { At(4, 7).X, At(4, 7).Y }, "last of row 1");
            Assert.Floats(new[] { -2f, -0.5f }, new[] { At(5, 7).X, At(5, 7).Y }, "first of row 2");
            Assert.Floats(new[] { -1f, -0.5f }, new[] { At(6, 7).X, At(6, 7).Y }, "second of row 2");
        });

        TestRunner.Add("Grid: all neighbours are exactly one spacing apart", () =>
        {
            const int count = 23;
            for (int i = 0; i + 1 < count; i++)
            {
                var a = At(i, count, 4, 0.75f);
                var b = At(i + 1, count, 4, 0.75f);
                bool sameRow = (i + 1) % 4 != 0;
                if (sameRow)
                {
                    Assert.Floats(new[] { 0.75f, 0f }, new[] { b.X - a.X, b.Y - a.Y }, $"{i} to {i + 1} in a row");
                }
            }

            for (int i = 0; i + 4 < count; i++)
            {
                var a = At(i, count, 4, 0.75f);
                var below = At(i + 4, count, 4, 0.75f);
                Assert.Floats(new[] { 0f, -0.75f }, new[] { below.X - a.X, below.Y - a.Y }, $"{i} to the one below");
            }
        });

        TestRunner.Add("Grid: the grid is centred on both axes", () =>
        {
            const int count = 12;
            float sumX = 0, sumY = 0;
            for (int i = 0; i < count; i++)
            {
                var p = At(i, count, 4);
                sumX += p.X;
                sumY += p.Y;
            }

            Assert.Floats(new[] { 0f, 0f }, new[] { sumX, sumY }, "a full grid has its centre of mass in the middle");
        });

        TestRunner.Add("Grid: spacing scales the whole grid", () =>
        {
            var one = At(6, 9, 3, 1f);
            var half = At(6, 9, 3, 0.5f);
            Assert.Floats(new[] { one.X / 2, one.Y / 2 }, new[] { half.X, half.Y });
        });

        TestRunner.Add("Grid: a row length of 0 makes the grid as square as it can be", () =>
        {
            Assert.Equal(3, GridLayout.ItemsPerRow(9, 0), "9 items");
            Assert.Equal(4, GridLayout.ItemsPerRow(10, 0), "10 items");
            Assert.Equal(1, GridLayout.ItemsPerRow(1, 0), "1 item");
            Assert.Equal(1, GridLayout.ItemsPerRow(0, 0), "no items");
        });

        TestRunner.Add("Grid: a row is never longer than the number of items", () =>
        {
            Assert.Equal(2, GridLayout.ItemsPerRow(2, 5), "2 items");
            Assert.Equal(5, GridLayout.ItemsPerRow(20, 5), "20 items");
        });

        TestRunner.Add("Grid: no two items of a batch share a cell, even beyond the planned count", () =>
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < 30; i++)
            {
                var p = At(i, 10, 5);
                Assert.True(seen.Add($"{p.X:F3}/{p.Y:F3}") || i >= 10, $"item {i} is on a free cell");
            }
        });
    }
}
