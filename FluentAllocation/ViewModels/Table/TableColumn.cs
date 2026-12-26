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

    public enum TableColumnKind
    {
        Text,
        Choice // edited with suggestions from Choices
    }

    // a column of an editable table: what its header says, which cell of a row it shows, and how it is sorted,
    // filtered and edited
    public sealed partial class TableColumn : ObservableObject
    {
        public TableColumn(string header, int cellIndex, double weight, TableColumnKind kind = TableColumnKind.Text, IReadOnlyList<string>? choices = null)
        {
            Header = header;
            CellIndex = cellIndex;
            Weight = weight;
            Kind = kind;
            Choices = choices ?? Array.Empty<string>();
        }

        public string Header { get; }

        public int CellIndex { get; }

        // its share of the width the table has to spare, against the other columns
        public double Weight { get; }

        public TableColumnKind Kind { get; }

        public IReadOnlyList<string> Choices { get; }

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
