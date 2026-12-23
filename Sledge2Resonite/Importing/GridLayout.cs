using System;
using System.Collections.Generic;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Where the items of a batch import go: a grid with the same distance between neighbours, filled left to right and
/// then bottom to top (the first item is at the bottom left), and centred on the point in front of the user. Works in the plane the user faces, X to the right
/// and Y up. Contains no engine types so it can be unit tested.
/// </summary>
internal static class GridLayout
{
    /// <summary>
    /// How many items are in a row. A positive setting is used as it is (but never more than there are items),
    /// otherwise the grid is as square as it can be.
    /// </summary>
    public static int ItemsPerRow(int count, int configured)
    {
        count = Math.Max(count, 1);
        return configured > 0
            ? Math.Min(configured, count)
            : Math.Max(1, (int)Math.Ceiling(Math.Sqrt(count)));
    }

    /// <summary>
    /// The offset of item <paramref name="index"/> from the centre of the grid, in units of <paramref name="spacing"/>
    /// already applied. The last row may be incomplete, its items keep the columns of the rows above.
    /// </summary>
    /// <param name="index">Position of the item in the batch, from 0.</param>
    /// <param name="count">How many items the batch has.</param>
    /// <param name="itemsPerRow">The setting for the row length, 0 or less for a square grid.</param>
    /// <param name="spacing">Distance between the centres of two neighbours.</param>
    public static (float X, float Y) Offset(int index, int count, int itemsPerRow, float spacing)
    {
        index = Math.Max(index, 0);

        // An item beyond the planned count still gets a cell of its own, so nothing lands on another item.
        int items = Math.Max(Math.Max(count, 1), index + 1);
        int perRow = ItemsPerRow(count, itemsPerRow);
        int rows = (items + perRow - 1) / perRow;
        int columns = Math.Min(perRow, items);

        int column = index % perRow;
        int row = index / perRow;

        float x = (column - ((columns - 1) / 2f)) * spacing;
        float y = (row - ((rows - 1) / 2f)) * spacing;
        return (x, y);
    }

    /// <summary>The extent of an imported item in the plane of the grid, in meters. Zero or less means it is not known.</summary>
    public readonly record struct ItemSize(float Width, float Height);

    /// <summary>
    /// The centres of all items of a batch when each item gets the room it needs. A cell is as wide and high as its
    /// item plus <paramref name="gap"/>, but never smaller than <paramref name="spacing"/>, so small items keep the
    /// distance of <see cref="Offset"/> and big ones no longer overlap their neighbours. An item of unknown size has
    /// a cell of <paramref name="spacing"/>. Items are placed left to right in rows of
    /// <see cref="ItemsPerRow"/> and rows above each other, the first row at the bottom. Every row starts at the same left edge (the columns of the
    /// full rows stay, an incomplete last row is not centred), the row is as high as its biggest cell, and
    /// the whole grid is centred on (0, 0). With no known sizes the result equals <see cref="Offset"/>.
    /// </summary>
    public static (float X, float Y)[] Pack(IReadOnlyList<ItemSize> sizes, int itemsPerRow, float spacing, float gap)
    {
        int count = sizes.Count;
        var result = new (float X, float Y)[count];
        if (count == 0)
        {
            return result;
        }

        int perRow = ItemsPerRow(count, itemsPerRow);
        int rows = (count + perRow - 1) / perRow;

        var cellWidth = new float[count];
        var cellHeight = new float[count];
        var rowWidth = new float[rows];
        var rowHeight = new float[rows];
        for (int i = 0; i < count; i++)
        {
            cellWidth[i] = Cell(sizes[i].Width, spacing, gap);
            cellHeight[i] = Cell(sizes[i].Height, spacing, gap);

            int row = i / perRow;
            rowWidth[row] += cellWidth[i];
            rowHeight[row] = Math.Max(rowHeight[row], cellHeight[i]);
        }

        float gridWidth = 0f;
        float gridHeight = 0f;
        for (int row = 0; row < rows; row++)
        {
            gridWidth = Math.Max(gridWidth, rowWidth[row]);
            gridHeight += rowHeight[row];
        }

        float rowBottom = -gridHeight / 2f;
        for (int row = 0; row < rows; row++)
        {
            float x = -gridWidth / 2f;
            float centreY = rowBottom + rowHeight[row] / 2f;
            for (int i = row * perRow; i < Math.Min(count, (row + 1) * perRow); i++)
            {
                result[i] = (x + cellWidth[i] / 2f, centreY);
                x += cellWidth[i];
            }

            rowBottom += rowHeight[row];
        }

        return result;
    }

    private static float Cell(float extent, float spacing, float gap) =>
        extent > 0f && float.IsFinite(extent) ? Math.Max(spacing, extent + gap) : spacing;
}
