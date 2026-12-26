using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sledge2Resonite.Particles.Plan;
using static Sledge2Resonite.Tests.TestRunner;

namespace Sledge2Resonite.Tests;

internal static class SpriteSheetTests
{
    /// <summary>The start of a VTF 7.4 with one sheet resource. Each sequence lists the grid cells of its frames.</summary>
    private static byte[] Vtf(int columns, int rows, int version, params int[][] sequences)
    {
        var stream = new MemoryStream();
        var w = new BinaryWriter(stream);
        w.Write([(byte)'V', (byte)'T', (byte)'F', 0]);
        w.Write(7u);
        w.Write(4u);
        w.Write(new byte[56]);
        w.Write(1u); // resources, at offset 68
        w.Write(new byte[8]);
        w.Write(0x10u);
        w.Write(88u);
        w.Write(0u); // data length, not used
        w.Write((uint)version);
        w.Write(sequences.Length);
        for (int s = 0; s < sequences.Length; s++)
        {
            w.Write(s);
            w.Write(0);
            w.Write(sequences[s].Length);
            w.Write(1f);
            foreach (int cell in sequences[s])
            {
                w.Write(0.1f);
                for (int image = 0; image < (version == 1 ? 4 : 1); image++)
                {
                    w.Write(cell % columns / (float)columns);
                    w.Write(cell / columns / (float)rows);
                    w.Write((cell % columns + 1) / (float)columns);
                    w.Write((cell / columns + 1) / (float)rows);
                }
            }
        }

        return stream.ToArray();
    }

    private static ParticlePlan Plan(float? rate, bool fps = false, bool fit = false, int sequence = 0) => new()
    {
        SheetRate = rate,
        SheetRateIsFps = fps,
        SheetFitsLifetime = fit,
        Sequence = new IntRange(sequence, sequence),
    };

    public static void Register()
    {
        foreach (int version in new[] { 0, 1 })
        {
            TestRunner.Add($"sprite sheet: the grid is read from a version {version} sheet", () =>
            {
                SpriteSheet sheet = SpriteSheet.Read(Vtf(4, 2, version, [0, 1, 2, 3, 4, 5]), out string problem);
                Assert.Null(problem);
                Assert.Equal(4, sheet.Columns);
                Assert.Equal(2, sheet.Rows);
                Assert.Equal("0,1,2,3,4,5", string.Join(",", sheet.Sequences[0].Cells));
            });
        }

        TestRunner.Add("sprite sheet: a cut off sheet is reported, not thrown", () =>
        {
            byte[] data = Vtf(4, 4, 1, [0, 1]);
            SpriteSheet sheet = SpriteSheet.Read(data.Take(data.Length - 20).ToArray(), out string problem);
            Assert.Null(sheet);
            Assert.Equal(true, problem != null);
        });

        TestRunner.Add("sprite sheet: uneven frames are marked for repacking", () =>
        {
            // The second frame is shorter than the first one, which sets the cell size.
            byte[] data = Vtf(4, 2, 0, [0, 1]);
            byte[] right = BitConverter.GetBytes(0.5f);
            int at = data.AsSpan().LastIndexOf(right);
            BitConverter.GetBytes(0.375f).CopyTo(data, at);
            SpriteSheet sheet = SpriteSheet.Read(data, out string problem);
            Assert.Null(problem);
            Assert.Equal(2, sheet.Sources.Count);
            Assert.Equal(0.375f, sheet.Sources[1][3]);
        });

        TestRunner.Add("sprite sheet: a grid that does not fill the texture", () =>
        {
            // 5 x 5 cells of 200 pixels in a texture of 1024, inset by half a pixel, 24 frames.
            byte[] data = Vtf(5, 5, 1, [Enumerable.Range(0, 24).ToArray()]);
            for (int cell = 0; cell < 24; cell++)
            {
                float left = ((cell % 5 * 200) + 0.5f) / 1024f, top = ((cell / 5 * 200) + 0.5f) / 1024f;
                float[] rect = [left, top, left + (199f / 1024f), top + (199f / 1024f)];
                for (int image = 0; image < 4; image++)
                {
                    // Sheet data at 88, header 12, sequence 16, then 68 bytes a frame: duration and four rectangles.
                    Buffer.BlockCopy(rect, 0, data, 88 + 12 + 16 + (cell * 68) + 4 + (image * 16), 16);
                }
            }

            SpriteSheet sheet = SpriteSheet.Read(data, out string problem);
            Assert.Null(problem);
            Assert.Equal(5, sheet.Columns);
            Assert.Equal(5, sheet.Rows);
            Assert.Equal(24, sheet.Sequences[0].Cells.Count);
            Assert.Equal(1000f / 1024f, sheet.UsedWidth);
            Assert.Equal(1000f / 1024f, sheet.UsedHeight);
        });

        TestRunner.Add("sheet repack: a row per animation, uneven frames stretched into equal cells", () =>
        {
            float[] left = [0f, 0f, 0.5f, 1f], right = [0.5f, 0f, 1f, 0.5f];
            SpriteSheet sheet = SheetRepack.Plan([(0, false, [left, right]), (1, false, [right])]);
            Assert.Equal(2, sheet.Columns);
            Assert.Equal(2, sheet.Rows);

            // A 2 x 2 image: each pixel's first byte names it.
            byte[] image = new byte[16];
            for (int i = 0; i < 4; i++)
            {
                image[i * 4] = (byte)(i + 1);
            }

            byte[] atlas = SheetRepack.Copy(image, 2, 2, sheet, out int width, out int height);
            Assert.Equal(2, width);
            Assert.Equal(4, height);
            // Cells are 1 x 2 pixels. Left frame: pixels 1 and 3. Right frame: pixel 2, stretched over both rows.
            Assert.Equal("1,2,3,2,2,2,2,2", string.Join(",", Enumerable.Range(0, 8).Select(i => atlas[i * 4])));
        });

        TestRunner.Add("trail length: from the file, else Source's 0.1 s", () =>
        {
            var plan = new ParticlePlan();
            Assert.Equal(0.1f, plan.TrailSeconds.Min);
            plan.TrailLength = new FloatRange(0.14f, 0.36f);
            Assert.Equal(0.36f, plan.TrailSeconds.Max);
        });

        TestRunner.Add("sprite sheet: a small still sprite keeps the grid", () =>
        {
            // 4 x 4 cells: an animation over the first 15, and one sprite half as wide inside the last cell.
            byte[] data = Vtf(4, 4, 1, [Enumerable.Range(0, 15).ToArray(), [15]]);
            float[] rect = [0.75f, 0.75f, 0.875f, 1f];
            for (int image = 0; image < 4; image++)
            {
                // Data at 88, header 12, sequence 16 and 15 frames of 68 bytes, sequence 16, then the frame's duration.
                Buffer.BlockCopy(rect, 0, data, 88 + 12 + 16 + (15 * 68) + 16 + 4 + (image * 16), 16);
            }

            SpriteSheet sheet = SpriteSheet.Read(data, out string problem);
            Assert.Null(problem);
            Assert.Equal(4, sheet.Columns);
            Assert.Equal(4, sheet.Rows);
            Assert.Null(sheet.Sources);
            Assert.Equal(15, sheet.Sequences[1].Cells[0]);
        });

        TestRunner.Add("turning an image: the top row becomes the right column", () =>
        {
            // 2 x 1 pixels (a, b) become 1 x 2 (a above b).
            byte[] turned = SheetRepack.Turn([1, 0, 0, 0, 2, 0, 0, 0], 2, 1);
            Assert.Equal("1,2", $"{turned[0]},{turned[4]}");
        });

        TestRunner.Add("trail width: one radius, and no more than speed times length", () =>
        {
            var plan = new ParticlePlan
            {
                Renderer = ParticleRendererKind.Trail,
                Size = FloatRange.Constant(2f),
                TrailLength = FloatRange.Constant(0.25f),
            };
            var still = plan.TrailWidths(1f);
            Assert.Equal(1f, still.Max);
            Assert.Equal(1f, still.End);

            plan.Speed = FloatRange.Constant(2f);
            var slow = plan.TrailWidths(1f);
            Assert.Equal(0.5f, slow.Start);
            Assert.Equal(0.5f, slow.End);
        });

        TestRunner.Add("sheet playback: frames a second become cycles over the life", () =>
        {
            var notes = new List<string>();
            SheetPlayback playback = SheetPlayback.For(SpriteSheet.Filled(4, 4), Plan(8f, fps: true), 4f, notes);
            Assert.Equal(2f, playback.CycleCount);
            Assert.Equal(false, playback.SingleRow);
            Assert.Equal(0, notes.Count);
        });

        TestRunner.Add("sheet playback: unused cells are not reached in a single cycle", () =>
        {
            SpriteSheet sheet = SpriteSheet.Read(Vtf(4, 4, 0, Enumerable.Range(0, 12).ToArray()), out _);
            Assert.Equal(0.75f, SheetPlayback.For(sheet, Plan(null, fit: true), 2f, new List<string>()).CycleCount);
        });

        TestRunner.Add("sheet playback: a sequence that is a row plays that row", () =>
        {
            SpriteSheet sheet = SpriteSheet.Read(Vtf(2, 2, 0, [0, 1], [2, 3]), out _);
            SheetPlayback playback = SheetPlayback.For(sheet, Plan(0.5f, sequence: 1), 2f, new List<string>());
            Assert.Equal(true, playback.SingleRow);
            Assert.Equal(1, playback.Row);
            Assert.Equal(1f, playback.CycleCount);
        });

        TestRunner.Add("sheet playback: still sprites get a random start cell and do not move", () =>
        {
            SpriteSheet sheet = SpriteSheet.Read(Vtf(2, 1, 0, [0], [1]), out _);
            ParticlePlan plan = Plan(0.1f);
            plan.Sequence = new IntRange(0, 1);
            SheetPlayback playback = SheetPlayback.For(sheet, plan, 2f, new List<string>());
            Assert.Equal(true, playback.RandomStart);
            Assert.Equal(0f, playback.CycleCount);
        });
    }
}
