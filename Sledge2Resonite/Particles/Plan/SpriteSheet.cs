using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Sledge2Resonite.Particles.Plan;

/// <summary>One animation of a sprite sheet: the grid cells it shows in order, counted left to right, top to bottom.</summary>
/// <param name="Number">The number a particle system selects it with ("sequence_number", "Sequence Random").</param>
/// <param name="Clamp">The animation stops on its last frame instead of starting again.</param>
internal sealed record SheetSequence(int Number, bool Clamp, IReadOnlyList<int> Cells);

/// <summary>
/// The sprite sheet of a particle texture as a grid. Source stores it in the sheet resource (0x10) of the VTF as a
/// texture rectangle for every frame; Resonite's TextureSheetAnimator only knows equal cells, so a sheet that does not
/// fit a grid is not read. Contains no engine types so it can be unit tested.
/// </summary>
internal sealed record SpriteSheet(int Columns, int Rows, IReadOnlyList<SheetSequence> Sequences)
{
    /// <summary>The share of the texture width the grid covers, from the left. Below 1 when there is an unused strip.</summary>
    public float UsedWidth { get; init; } = 1f;

    /// <summary>The share of the texture height the grid covers, from the top.</summary>
    public float UsedHeight { get; init; } = 1f;

    /// <summary>Set when the sheet fits no grid: what to copy into each cell first (see <see cref="SheetRepack"/>).</summary>
    public IReadOnlyList<float[]> Sources { get; init; }

    private const uint SheetResource = 0x10;
    private const int MaxCellsPerSide = 64;
    private const int MaxSequences = 64;
    private const int MaxFrames = 1024;

    /// <summary>How far, in cells, a rectangle may be off the grid (sheets are often inset by half a texel).</summary>
    private const float Tolerance = 0.1f;

    /// <summary>A sheet whose one animation fills every cell, for a VTF with several frames that was laid out as an atlas.</summary>
    public static SpriteSheet Filled(int columns, int rows) =>
        new(columns, rows, [new SheetSequence(0, false, Enumerable.Range(0, columns * rows).ToArray())]);

    /// <summary>
    /// Reads the sheet of a VTF file (version 7.3 or newer). Returns null when it has none, and null with a reason in
    /// <paramref name="problem"/> when it has one that cannot be used.
    /// </summary>
    public static SpriteSheet Read(byte[] vtf, out string problem)
    {
        problem = null;
        if (vtf == null || vtf.Length < 80 || vtf[0] != 'V' || vtf[1] != 'T' || vtf[2] != 'F' || vtf[3] != 0)
        {
            return null;
        }

        // Header: version at 4 and 8, the number of resources at 68, the resources (type, offset) from 80.
        uint major = BitConverter.ToUInt32(vtf, 4), minor = BitConverter.ToUInt32(vtf, 8);
        if (major != 7 || minor < 3)
        {
            return null;
        }

        uint resources = Math.Min(BitConverter.ToUInt32(vtf, 68), 32u);
        for (int i = 0; i < resources && 88 + (i * 8) < vtf.Length; i++)
        {
            if (BitConverter.ToUInt32(vtf, 80 + (i * 8)) != SheetResource)
            {
                continue;
            }

            try
            {
                return Parse(vtf, BitConverter.ToUInt32(vtf, 84 + (i * 8)), out problem);
            }
            catch (Exception ex) when (ex is EndOfStreamException or ArgumentException)
            {
                problem = "the sheet data is cut off or damaged";
                return null;
            }
        }

        return null;
    }

    private static SpriteSheet Parse(byte[] vtf, uint offset, out string problem)
    {
        problem = null;
        using var reader = new BinaryReader(new MemoryStream(vtf, checked((int)offset), vtf.Length - checked((int)offset)));
        reader.ReadUInt32(); // length of the data
        uint version = reader.ReadUInt32();
        int sequenceCount = reader.ReadInt32();
        if (version > 1 || sequenceCount <= 0 || sequenceCount > MaxSequences)
        {
            problem = $"unknown sheet version {version} or sequence count {sequenceCount}";
            return null;
        }

        var sequences = ReadSequences(reader, version, sequenceCount, out problem);
        if (sequences == null || sequences.Count == 0)
        {
            return null;
        }

        if (!TryGetGrid(sequences, out int columns, out int rows, out problem))
        {
            return null;
        }

        var result = BuildSequences(sequences, columns, rows, out problem);
        if (result.Count == 0 && TryGetPaddedGrid(sequences, out SpriteSheet padded))
        {
            problem = null;
            return padded;
        }

        if (result.Count == 0 && SheetRepack.Plan(sequences) is { } repacked && repacked.Columns <= MaxCellsPerSide && repacked.Rows <= MaxCellsPerSide)
        {
            problem = null;
            return repacked;
        }

        // An empty list means a frame did not fit the grid (problem says so): there is no usable sheet then.
        return result.Count == 0 ? null : new SpriteSheet(columns, rows, result);
    }

    private static List<(int Number, bool Clamp, List<float[]> Frames)> ReadSequences(
        BinaryReader reader, uint version, int sequenceCount, out string problem)
    {
        problem = null;
        var sequences = new List<(int Number, bool Clamp, List<float[]> Frames)>();
        for (int s = 0; s < sequenceCount; s++)
        {
            int number = reader.ReadInt32();
            bool clamp = reader.ReadInt32() != 0;
            int frameCount = reader.ReadInt32();
            reader.ReadSingle(); // total duration
            if (frameCount <= 0 || frameCount > MaxFrames)
            {
                problem = $"sequence {number} has {frameCount} frames";
                return new List<(int Number, bool Clamp, List<float[]> Frames)>();
            }

            var frames = ReadFrames(reader, version, frameCount);
            sequences.Add((number, clamp, frames));
        }

        return sequences;
    }

    private static List<float[]> ReadFrames(BinaryReader reader, uint version, int frameCount)
    {
        var frames = new List<float[]>(frameCount);
        for (int f = 0; f < frameCount; f++)
        {
            reader.ReadSingle(); // duration of the frame

            // Version 1 has four images a frame (for multi texture sprites), only the first is used.
            var rect = new[] { reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle() };
            if (version == 1 && reader.ReadBytes(3 * 4 * sizeof(float)).Length < 3 * 4 * sizeof(float))
            {
                throw new EndOfStreamException();
            }

            frames.Add(rect);
        }

        return frames;
    }

    private static bool TryGetGrid(
        List<(int Number, bool Clamp, List<float[]> Frames)> sequences,
        out int columns, out int rows, out string problem)
    {
        problem = null;

        // Left, top, right, bottom. The first rectangle gives the size of a cell, all others have to match it.
        float width = sequences[0].Frames[0][2] - sequences[0].Frames[0][0];
        float height = sequences[0].Frames[0][3] - sequences[0].Frames[0][1];
        if (!(width > 0f && height > 0f && width <= 1.001f && height <= 1.001f))
        {
            problem = "a frame has no usable size";
            columns = rows = 0;
            return false;
        }

        columns = (int)MathF.Round(1f / width);
        rows = (int)MathF.Round(1f / height);
        if (columns < 1 || rows < 1 || columns > MaxCellsPerSide || rows > MaxCellsPerSide)
        {
            problem = $"the frames would need a {columns}x{rows} grid";
            return false;
        }

        return true;
    }

    /// <summary>
    /// A grid that does not fill the texture, such as cells of 200 pixels in a texture of 1024. The distance between
    /// the frames gives the cell size; the material then has to be scaled to the part the grid covers.
    /// </summary>
    private static bool TryGetPaddedGrid(List<(int Number, bool Clamp, List<float[]> Frames)> sequences, out SpriteSheet sheet)
    {
        sheet = null;
        var frames = sequences.SelectMany(s => s.Frames).ToList();
        float cellWidth = Pitch(frames, 0), cellHeight = Pitch(frames, 1);
        if (!(cellWidth >= 1f / MaxCellsPerSide && cellHeight >= 1f / MaxCellsPerSide && cellWidth <= 1f && cellHeight <= 1f))
        {
            return false;
        }

        int columns = (int)MathF.Floor((1f / cellWidth) + Tolerance), rows = (int)MathF.Floor((1f / cellHeight) + Tolerance);
        float usedWidth = MathF.Min(columns * cellWidth, 1f), usedHeight = MathF.Min(rows * cellHeight, 1f);

        // The rectangles as parts of the covered area, where they have to fit a plain grid.
        var scaled = sequences.Select(s => (s.Number, s.Clamp, s.Frames
            .Select(r => new[] { r[0] / usedWidth, r[1] / usedHeight, r[2] / usedWidth, r[3] / usedHeight }).ToList())).ToList();
        var result = BuildSequences(scaled, columns, rows, out _);
        if (result.Count == 0)
        {
            return false;
        }

        sheet = new SpriteSheet(columns, rows, result) { UsedWidth = usedWidth, UsedHeight = usedHeight };
        return true;
    }

    /// <summary>The smallest distance between two frame positions on one axis (0 = left, 1 = top), or the frame size.</summary>
    private static float Pitch(List<float[]> frames, int axis)
    {
        float size = frames[0][axis + 2] - frames[0][axis];
        float[] starts = frames.Select(r => r[axis]).Order().ToArray();

        // The first position that is clearly further on than the lowest one.
        foreach (float start in starts)
        {
            if (start - starts[0] > size / 2f)
            {
                return start - starts[0];
            }
        }

        // Only one column or row: the rectangle is inset by the same amount on both sides.
        return frames[0][axis + 2] + frames[0][axis];
    }

    private static List<SheetSequence> BuildSequences(
        List<(int Number, bool Clamp, List<float[]> Frames)> sequences,
        int columns, int rows, out string problem)
    {
        problem = null;
        var result = new List<SheetSequence>();

        // A few still sprites smaller than a cell (antlion_goop3: 3 among 82 frames) do not make the grid wrong: each one
        // takes the cell it lies in. Anything more uneven is left to the repacking.
        int all = sequences.Sum(s => s.Frames.Count);
        int fitting = sequences.Sum(s => s.Frames.Count(r => TryGetCell(r, columns, rows, out _)));
        bool mostlyGrid = fitting * 10 >= all * 9;

        foreach ((int number, bool clamp, List<float[]> frames) in sequences)
        {
            var cells = new List<int>(frames.Count);
            foreach (float[] rect in frames)
            {
                if (!TryGetCell(rect, columns, rows, out int cell)
                    && !(mostlyGrid && frames.Count == 1 && TryGetContainingCell(rect, columns, rows, out cell)))
                {
                    problem = FormattableString.Invariant(
                        $"its frames are not equal cells of a grid (a {columns}x{rows} grid from the first frame; sequence {number} has a frame from {rect[0]:0.####},{rect[1]:0.####} to {rect[2]:0.####},{rect[3]:0.####})");
                    return new List<SheetSequence>();
                }

                cells.Add(cell);
            }

            result.Add(new SheetSequence(number, clamp, cells));
        }

        return result;
    }

    private static bool TryGetContainingCell(float[] rect, int columns, int rows, out int cell)
    {
        float left = rect[0] * columns, top = rect[1] * rows, right = rect[2] * columns, bottom = rect[3] * rows;
        int column = (int)MathF.Floor(left + Tolerance), row = (int)MathF.Floor(top + Tolerance);
        cell = (row * columns) + column;
        return column >= 0 && column < columns && row >= 0 && row < rows
               && right <= column + 1 + Tolerance && bottom <= row + 1 + Tolerance;
    }

    private static bool TryGetCell(float[] rect, int columns, int rows, out int cell)
    {
        float left = rect[0] * columns, top = rect[1] * rows, right = rect[2] * columns, bottom = rect[3] * rows;
        int column = (int)MathF.Round(left), row = (int)MathF.Round(top);
        bool onGrid = column >= 0 && column < columns && row >= 0 && row < rows
                      && MathF.Abs(left - column) <= Tolerance && MathF.Abs(top - row) <= Tolerance
                      && MathF.Abs(right - column - 1) <= Tolerance && MathF.Abs(bottom - row - 1) <= Tolerance;
        cell = (row * columns) + column;
        return onGrid;
    }
}

/// <summary>The settings of a TextureSheetAnimator for one particle system.</summary>
/// <param name="SingleRow">Play one row of the grid instead of the whole grid.</param>
/// <param name="Row">The row to play, or the first row if RandomRow is true.</param>
/// <param name="RandomRow">Choose a random row for each particle.</param>
/// <param name="RandomStart">Every particle starts at a random cell.</param>
/// <param name="CycleCount">How often the animation runs during the life of a particle.</param>
internal sealed record SheetPlayback(bool SingleRow, int Row, bool RandomRow, bool RandomStart, float CycleCount)
{
    /// <summary>
    /// Maps the sheet and the animation settings of a system to what the animator can do. What it cannot do is added
    /// to <paramref name="notes"/>.
    /// </summary>
    /// <param name="lifetime">The mean life of a particle in seconds.</param>
    public static SheetPlayback For(SpriteSheet sheet, ParticlePlan plan, float lifetime, List<string> notes)
    {
        int cells = sheet.Columns * sheet.Rows;
        List<SheetSequence> chosen = GetChosenSequences(sheet, plan, notes);

        if (chosen.All(s => s.Cells.Count == 1) && cells > 1)
            return ForStillSprites(sheet, chosen, cells, notes);

        if (sheet.Rows > 1 && chosen.All(s => IsRow(sheet, s)))
            return ForRows(sheet, plan, lifetime, chosen, notes);

        return ForSequence(plan, lifetime, chosen, cells, notes);
    }

    private static List<SheetSequence> GetChosenSequences(SpriteSheet sheet, ParticlePlan plan, List<string> notes)
    {
        List<SheetSequence> chosen = sheet.Sequences.Count == 1
            ? sheet.Sequences.ToList()
            : sheet.Sequences.Where(s => s.Number >= plan.Sequence.Min && s.Number <= plan.Sequence.Max).ToList();
        if (chosen.Count == 0)
        {
            notes.Add($"the sheet has no sequence {plan.Sequence.Min} to {plan.Sequence.Max}, the first one is used.");
            chosen.Add(sheet.Sequences[0]);
        }

        return chosen;
    }

    private static SheetPlayback ForStillSprites(SpriteSheet sheet, List<SheetSequence> chosen, int cells, List<string> notes)
    {
        if (chosen.Count == 1)
        {
            int cell = chosen[0].Cells[0];
            if (cell % sheet.Columns != 0)
                notes.Add($"the sprite is cell {cell} of the sheet, which cannot be selected; the first cell of its row is shown.");

            return new SheetPlayback(true, cell / sheet.Columns, false, false, 0f);
        }

        if (chosen.Count != cells)
            notes.Add($"Source picks one of {chosen.Count} still sprites; here any of the {cells} cells can show.");

        return new SheetPlayback(false, 0, false, true, 0f);
    }

    private static SheetPlayback ForRows(SpriteSheet sheet, ParticlePlan plan, float lifetime, List<SheetSequence> chosen, List<string> notes)
    {
        bool random = chosen.Count == sheet.Rows;
        if (chosen.Count > 1 && !random)
            notes.Add($"Source picks one of {chosen.Count} sequences; the first one is used.");

        float rowCycles = Cycles(plan, sheet.Columns, lifetime, chosen[0].Clamp, notes);
        return new SheetPlayback(true, random ? 0 : chosen[0].Cells[0] / sheet.Columns, random, false, rowCycles);
    }

    private static SheetPlayback ForSequence(ParticlePlan plan, float lifetime, List<SheetSequence> chosen, int cells, List<string> notes)
    {
        SheetSequence sequence = chosen[0];
        if (chosen.Count > 1)
            notes.Add($"Source picks one of {chosen.Count} sequences; the first one is used.");

        int frames = sequence.Cells.Count;
        float cycles = Cycles(plan, frames, lifetime, sequence.Clamp, notes);
        if (!sequence.Cells.SequenceEqual(Enumerable.Range(0, frames)))
        {
            notes.Add($"sprite sheet sequence {sequence.Number} is not the start of the sheet; the whole sheet is played.");
        }
        else if (frames < cells)
        {
            // The animator counts cycles of the whole sheet. Up to one run of the sequence can stop before the unused cells.
            if (cycles <= 1f)
                cycles *= (float)frames / cells;
            else
                notes.Add($"the animation loops and the sheet has {cells - frames} unused cells, which are played too.");
        }

        return new SheetPlayback(false, 0, false, false, cycles);
    }

    private static bool IsRow(SpriteSheet sheet, SheetSequence sequence) =>
        sequence.Cells.Count == sheet.Columns
        && sequence.Cells[0] % sheet.Columns == 0
        && sequence.Cells.SequenceEqual(Enumerable.Range(sequence.Cells[0], sheet.Columns));

    private static float Cycles(ParticlePlan plan, int frames, float lifetime, bool clamp, List<string> notes)
    {
        float cycles;
        if (plan.SheetFitsLifetime)
        {
            cycles = 1f;
        }
        else if (plan.SheetRate is { } rate)
        {
            cycles = plan.SheetRateIsFps ? rate / frames * lifetime : rate * lifetime;
        }
        else
        {
            cycles = 0f;
        }

        if (clamp && cycles > 1f)
        {
            notes.Add("the animation stops on its last frame in Source; here it plays once over the whole life.");
            return 1f;
        }

        return cycles;
    }
}