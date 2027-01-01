using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;

namespace FluentAllocation.ViewModels.Table
{
    public enum TableSortDirection
    {
        None,
        Ascending,
        Descending
    }

    // what the cells of a column hold, which picks their editor
    public enum TableColumnKind
    {
        Text,
        Choice, // picked from Choices, or left empty
        Number // a whole number from 0, typed or stepped
    }

    // a column of a data table:
    // what its column title says, which cell of a row it shows, and how it is sorted, filtered and edited
    public sealed partial class TableColumn : ObservableObject
    {
        public TableColumn(string header, int cellIndex, double weight, TableColumnKind kind = TableColumnKind.Text, IReadOnlyList<string>? choices = null, bool isReadOnly = false, bool isNumber = false, bool startsGroup = false, bool fitsContent = false, bool canRename = false, bool canRemove = false)
        {
            Header = header;
            CellIndex = cellIndex;
            Weight = weight;
            Kind = kind;
            Choices = choices ?? Array.Empty<string>();
            IsReadOnly = isReadOnly;
            IsNumber = isNumber;
            StartsGroup = startsGroup;
            FitsContent = fitsContent;
            CanRename = canRename;
            CanRemove = canRemove;
        }

        // the column title; a column the user may rename (an attribute) changes it in place
        [ObservableProperty]
        public partial string Header { get; set; }

        // renamed and removed by the user, through the Rename and Remove of its table
        public bool CanRename { get; }

        public bool CanRemove { get; }

        public int CellIndex { get; } // which cell of a row the column shows

        // its share of the width of the table, against the other columns; a drag on its edge changes it
        [ObservableProperty]
        public partial double Weight { get; set; }

        // as wide as its column title or its widest text, whichever needs more, in place of a share (the Id);
        // never dragged
        public bool FitsContent { get; }

        public TableColumnKind Kind { get; }

        // the suggestions of a choice column; they follow the data they come from, so they can change
        public IReadOnlyList<string> Choices { get; set; }

        // the choices of the choice editor for one row, with a detail and some not to be picked;
        // null lists Choices as they are
        public Func<TableRow, IReadOnlyList<TableChoice>>? ChoicesFor { get; init; }

        // worked out from other data: shown, sorted and filtered, never typed into, pasted over or cleared
        public bool IsReadOnly { get; }

        // edited in a table that is otherwise only looked at (the option of a participant in the result), through its
        // editor only: never pasted over or cleared
        public bool IsEditable { get; init; }

        // holds whole numbers, which stand on the side of the cell the settings say (right by default)
        public bool IsNumber { get; }

        // a group line before it sets it and the columns after it apart from those before
        public bool StartsGroup { get; }

        [ObservableProperty]
        public partial TableSortDirection SortDirection { get; set; }

        [ObservableProperty]
        public partial bool IsVisible { get; set; } = true;

        // the texts a row may have here to be shown; null while the column does not filter
        public IReadOnlySet<string>? Filter { get; private set; }

        [ObservableProperty]
        public partial bool IsFiltered { get; private set; }

        internal void SetFilter(IReadOnlySet<string>? filter)
        {
            Filter = filter;
            IsFiltered = filter != null;
        }
    }
}
