using System.Collections.Generic;
using System.ComponentModel;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // one row of a DataTable; the rows are recycled while the table scrolls, so Show binds a row to other data
    public sealed partial class DataTableRow : UserControl
    {
        private TableRow? _row;
        private DataTable? _owner;

        public DataTableRow()
        {
            InitializeComponent();
            Height = DataTable.RowHeight;
            CheckColumn.Width = new GridLength(DataTable.CheckColumnWidth);
            Check.Margin = new Thickness(DataTable.CheckInset, 0, 0, 0);
        }

        public void Show(DataTable owner, TableRow? row, IReadOnlyList<TableColumn> columns)
        {
            Cells.Owner = owner;
            _owner = owner;
            CheckColumn.Width = new GridLength(owner.CheckWidth);
            Check.Visibility = owner.IsStatic ? Visibility.Collapsed : Visibility.Visible;
            RowFill.BorderThickness = new Thickness(0, row?.ContinuesRow == true ? 0 : 1, 0, 0);

            while (Cells.Children.Count > columns.Count) Cells.Children.RemoveAt(Cells.Children.Count - 1);
            while (Cells.Children.Count < columns.Count) Cells.Children.Add(new DataTableCell());
            for (int index = 0; index < columns.Count; index++)
            {
                ((DataTableCell)Cells.Children[index]).Show(row?.Cells[columns[index].CellIndex], columns[index]);
            }
            Cells.Relayout();

            if (_row != null) _row.PropertyChanged -= Row_PropertyChanged;
            _row = row;
            if (_row != null) _row.PropertyChanged += Row_PropertyChanged;
            UpdateState();
        }

        // shows the same row again, after a setting changed how its cells look
        public void Reshow(DataTable owner, IReadOnlyList<TableColumn> columns) => Show(owner, _row, columns);

        // lays the cells out again after the column widths changed
        public void Relayout() => Cells.Relayout();

        private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TableRow.IsChecked)) UpdateState();
        }

        private void Check_Click(object sender, RoutedEventArgs e)
        {
            if (_row == null) return;
            if (_owner != null) _owner.BoxClicked(_row, Check.IsChecked == true);
            else _row.IsChecked = Check.IsChecked == true;
            UpdateState(); // the box shows the tick of the row, also where a Shift click left it as it was
        }

        public bool Shows(TableRow? row) => row != null && ReferenceEquals(_row, row);

        // marks the cell in the given column as the current one, and no other; -1 marks none
        public void Mark(int column)
        {
            for (int index = 0; index < Cells.Children.Count; index++) ((DataTableCell)Cells.Children[index]).SetMarked(index == column);
        }

        // the table captures the pointer for a press, so the release reaches the cells through the table; the cell
        // in the given column is the one under the pointer
        public void Release(int hoveredColumn)
        {
            for (int index = 0; index < Cells.Children.Count; index++) ((DataTableCell)Cells.Children[index]).Release(index == hoveredColumn);
        }

        private void UpdateState()
        {
            bool isChecked = _row?.IsChecked == true;
            Check.IsChecked = isChecked;
            VisualStateManager.GoToState(this, isChecked ? "Checked" : "Normal", false);
        }
    }
}
