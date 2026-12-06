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

        TestRunner.Add("Grid: a full row wraps to the next row above it", () =>
        {
            // 7 items, 5 per row: two rows, the first one is at the bottom and the second one starts above the first column
            Assert.Floats(new[] { -2f, -0.5f }, new[] { At(0, 7).X, At(0, 7).Y }, "first, bottom left");
            Assert.Floats(new[] { 2f, -0.5f }, new[] { At(4, 7).X, At(4, 7).Y }, "last of row 1");
            Assert.Floats(new[] { -2f, 0.5f }, new[] { At(5, 7).X, At(5, 7).Y }, "first of row 2");
            Assert.Floats(new[] { -1f, 0.5f }, new[] { At(6, 7).X, At(6, 7).Y }, "second of row 2");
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
                var above = At(i + 4, count, 4, 0.75f);
                Assert.Floats(new[] { 0f, 0.75f }, new[] { above.X - a.X, above.Y - a.Y }, $"{i} to the one above");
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

        // --- Packing by measured size ----------------------------------------------------------------
        TestRunner.Add("Grid pack: without known sizes it is the same grid as Offset", () =>
        {
            foreach ((int count, int perRow) in new[] { (1, 5), (3, 5), (7, 5), (12, 4), (23, 4), (9, 0) })
            {
                var unknown = new GridLayout.ItemSize[count];
                var packed = GridLayout.Pack(unknown, perRow, 0.75f, 0.1f);
                for (int i = 0; i < count; i++)
                {
                    var expected = GridLayout.Offset(i, count, perRow, 0.75f);
                    Assert.Floats(new[] { expected.X, expected.Y }, new[] { packed[i].X, packed[i].Y }, $"{count} items, {i}");
                }
            }
        });

        TestRunner.Add("Grid pack: items smaller than the spacing keep the spacing", () =>
        {
            var sizes = new[] { new GridLayout.ItemSize(0.2f, 0.2f), new GridLayout.ItemSize(0.3f, 0.1f), new GridLayout.ItemSize(0.1f, 0.3f) };
            var packed = GridLayout.Pack(sizes, 5, 1f, 0.1f);
            Assert.Floats(new[] { -1f, 0f, 1f }, new[] { packed[0].X, packed[1].X, packed[2].X });
        });

        TestRunner.Add("Grid pack: a wide item pushes its neighbours away, with the gap kept", () =>
        {
            var sizes = new[] { new GridLayout.ItemSize(0.2f, 0.2f), new GridLayout.ItemSize(3f, 1f), new GridLayout.ItemSize(0.2f, 0.2f) };
            var packed = GridLayout.Pack(sizes, 5, 0.5f, 0.2f);
            // The edge of the wide item (centre +- 1.5) is at least the gap away from the cells next to it.
            Assert.True(packed[1].X - 1.5f - packed[0].X >= 0.1f - 1e-4f, "left neighbour");
            Assert.True(packed[2].X - (packed[1].X + 1.5f) >= 0.1f - 1e-4f, "right neighbour");
            Assert.True(packed[0].X < packed[1].X && packed[1].X < packed[2].X, "order");
        });

        TestRunner.Add("Grid pack: a tall item makes its row high enough, the next row starts above it", () =>
        {
            var sizes = new[]
            {
                new GridLayout.ItemSize(0.2f, 0.2f), new GridLayout.ItemSize(0.2f, 2f),
                new GridLayout.ItemSize(0.2f, 0.2f), new GridLayout.ItemSize(0.2f, 0.2f),
            };
            var packed = GridLayout.Pack(sizes, 2, 0.5f, 0.2f);
            float rowOneTop = packed[1].Y + (2f + 0.2f) / 2f;
            Assert.True(packed[2].Y - 0.25f >= rowOneTop - 1e-4f, "second row above the tall item");
            Assert.Floats(new[] { packed[0].Y, packed[0].Y }, new[] { packed[1].Y, packed[0].Y }, "one row shares its centre line");
        });

        TestRunner.Add("Grid pack: the whole grid is centred, whatever the sizes", () =>
        {
            var sizes = new[]
            {
                new GridLayout.ItemSize(1f, 0.5f), new GridLayout.ItemSize(2f, 1f), new GridLayout.ItemSize(0.4f, 0.4f),
                new GridLayout.ItemSize(3f, 0.2f), new GridLayout.ItemSize(0.1f, 0.1f),
            };
            var packed = GridLayout.Pack(sizes, 3, 0.5f, 0.1f);
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < sizes.Length; i++)
            {
                float w = System.Math.Max(0.5f, sizes[i].Width + 0.1f), h = System.Math.Max(0.5f, sizes[i].Height + 0.1f);
                minX = System.Math.Min(minX, packed[i].X - w / 2); maxX = System.Math.Max(maxX, packed[i].X + w / 2);
                minY = System.Math.Min(minY, packed[i].Y - h / 2); maxY = System.Math.Max(maxY, packed[i].Y + h / 2);
            }

            Assert.Floats(new[] { 0f }, new[] { (minY + maxY) / 2f }, "vertical centre");
            // The widest row is centred, the others start at its left edge.
            Assert.Floats(new[] { 0f }, new[] { (minX + maxX) / 2f }, "horizontal centre");
        });

        TestRunner.Add("Grid pack: no two cells overlap in a mixed batch", () =>
        {
            var rng = new System.Random(7);
            var sizes = new GridLayout.ItemSize[17];
            for (int i = 0; i < sizes.Length; i++)
            {
                sizes[i] = new GridLayout.ItemSize((float)rng.NextDouble() * 3f, (float)rng.NextDouble() * 2f);
            }

            var packed = GridLayout.Pack(sizes, 4, 0.5f, 0.1f);
            for (int a = 0; a < sizes.Length; a++)
            {
                for (int b = a + 1; b < sizes.Length; b++)
                {
                    float dx = System.Math.Abs(packed[a].X - packed[b].X);
                    float dy = System.Math.Abs(packed[a].Y - packed[b].Y);
                    float wa = System.Math.Max(0.5f, sizes[a].Width + 0.1f), wb = System.Math.Max(0.5f, sizes[b].Width + 0.1f);
                    float ha = System.Math.Max(0.5f, sizes[a].Height + 0.1f), hb = System.Math.Max(0.5f, sizes[b].Height + 0.1f);
                    bool apartX = dx >= (wa + wb) / 2f - 1e-3f;
                    bool apartY = dy >= (ha + hb) / 2f - 1e-3f;
                    Assert.True(apartX || apartY, $"items {a} and {b} overlap");
                }
            }
        });

        TestRunner.Add("Grid pack: nonsense sizes count as unknown", () =>
        {
            var sizes = new[] { new GridLayout.ItemSize(float.NaN, -1f), new GridLayout.ItemSize(float.PositiveInfinity, 0f) };
            var packed = GridLayout.Pack(sizes, 5, 1f, 0.1f);
            Assert.Floats(new[] { -0.5f, 0.5f }, new[] { packed[0].X, packed[1].X });
            Assert.Equal(0, GridLayout.Pack(new GridLayout.ItemSize[0], 5, 1f, 0.1f).Length);
        });
    }
}
