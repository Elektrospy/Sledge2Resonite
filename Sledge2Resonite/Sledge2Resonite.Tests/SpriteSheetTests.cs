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

        TestRunner.Add("sprite sheet: frames that do not fit one grid give no sheet", () =>
        {
            // The second frame is half as wide as the first one, which sets the cell size.
            byte[] data = Vtf(4, 2, 0, [0, 1]);
            byte[] right = BitConverter.GetBytes(0.5f);
            int at = data.AsSpan().LastIndexOf(right);
            BitConverter.GetBytes(0.375f).CopyTo(data, at);
            SpriteSheet sheet = SpriteSheet.Read(data, out string problem);
            Assert.Null(sheet);
            Assert.Equal("its frames are not equal cells of a grid", problem);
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
