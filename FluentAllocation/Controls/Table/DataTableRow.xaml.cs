using System.Collections.Generic;
using System.ComponentModel;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace FluentAllocation.Controls
{
    // one row of a DataTable; the rows are recycled while the table scrolls, so Show binds a row to other data
    public sealed partial class DataTableRow : UserControl
    {
        private TableRow? _row;
        private bool _pointerOver;
        private bool _pressed;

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

            while (Cells.Children.Count > columns.Count) Cells.Children.RemoveAt(Cells.Children.Count - 1);
            while (Cells.Children.Count < columns.Count) Cells.Children.Add(new DataTableCell());
            for (int index = 0; index < columns.Count; index++)
            {
                ((DataTableCell)Cells.Children[index]).Show(row?.Cells[columns[index].CellIndex], columns[index]);
            }
            Cells.Relayout();

            if (_row != null) _row.PropertyChanged -= Row_PropertyChanged;

            // a row element the repeater moves away from under the pointer gets no PointerExited and kept its hover
            // on the new row (seen after an undo); given another row, it starts without hover and press
            if (!ReferenceEquals(_row, row))
            {
                _pointerOver = false;
                _pressed = false;
            }

            _row = row;
            if (_row != null) _row.PropertyChanged += Row_PropertyChanged;
            UpdateState();
        }

        // lays the cells out again after the column widths changed
        public void Relayout() => Cells.Relayout();

        private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TableRow.IsChecked)) UpdateState();
        }

        private void Check_Click(object sender, RoutedEventArgs e)
        {
            if (_row != null) _row.IsChecked = Check.IsChecked == true;
        }

        private void Root_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            _pointerOver = true;
            UpdateState();
        }

        private void Root_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _pointerOver = false;
            _pressed = false;
            UpdateState();
        }

        // a press on the row only marks it pressed; the table handles the press for the cells
        private void Root_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            _pressed = true;
            UpdateState();
        }

        private void Root_PointerReleased(object sender, PointerRoutedEventArgs e) => Release();

        // the table captures the pointer for a block, so the release reaches the row through the table
        public void Release()
        {
            if (!_pressed) return;
            _pressed = false;
            UpdateState();
        }

        private void UpdateState()
        {
            bool isChecked = _row?.IsChecked == true;
            Check.IsChecked = isChecked;
            string state = _pressed ? "Pressed" : _pointerOver ? "Hover" : "Normal";
            VisualStateManager.GoToState(this, isChecked ? (state == "Normal" ? "Checked" : "Checked" + state) : state, false);
        }
    }
}
