using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace FluentAllocation.ViewModels.Table
{
    // a row of a data table: one cell per column of the table, and whether its check box is ticked
    public sealed partial class TableRow : ObservableObject
    {
        public TableRow(IEnumerable<string> cells)
        {
            Cells = cells.Select(text => new TableCell(text)).ToList();
        }

        public TableRow(IEnumerable<TableCell> cells)
        {
            Cells = cells.ToList();
        }

        public IReadOnlyList<TableCell> Cells { get; }

        [ObservableProperty]
        public partial bool IsChecked { get; set; }

        // a second line of the row above it (a round with two for one option): no line is drawn between the two
        public bool ContinuesRow { get; init; }
    }

    // a block of cells by their places on screen:
    // rows of the visible rows, columns of the shown columns; both ends belong to the block
    public readonly record struct TableRange(int Top, int Left, int Bottom, int Right)
    {
        public static TableRange Between(int row, int column, int otherRow, int otherColumn)
        {
            return new TableRange(Math.Min(row, otherRow), Math.Min(column, otherColumn), Math.Max(row, otherRow), Math.Max(column, otherColumn));
        }

        public bool IsSingleCell => Top == Bottom && Left == Right;
    }

    // a value a column filters on, how many rows have it, and whether the filter lets it through
    public sealed partial class TableFilterValue : ObservableObject
    {
        public TableFilterValue(string value, int count, bool isSelected)
        {
            Value = value;
            Count = count;
            IsSelected = isSelected;
        }

        public string Value { get; } // empty for the rows that have nothing there

        public int Count { get; }

        [ObservableProperty]
        public partial bool IsSelected { get; set; }
    }

    // the rows of one value of the group column; they sit together in the visible rows, from Start on
    public sealed class TableGroup
    {
        public TableGroup(string key, int start, IEnumerable<TableRow> rows)
        {
            Key = key;
            Start = start;
            foreach (TableRow row in rows) Rows.Add(row);
        }

        public string Key { get; } // empty for the rows without a value

        public int Start { get; } // the place of its first row in the visible rows

        public ObservableCollection<TableRow> Rows { get; } = [];
    }
}
