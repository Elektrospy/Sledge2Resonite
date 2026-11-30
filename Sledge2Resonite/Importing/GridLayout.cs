using System;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Where the items of a batch import go: a grid with the same distance between neighbours, filled left to right and
/// then top to bottom, and centred on the point in front of the user. Works in the plane the user faces, X to the right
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

        float x = (column - (columns - 1) / 2f) * spacing;
        float y = ((rows - 1) / 2f - row) * spacing;
        return (x, y);
    }
}
