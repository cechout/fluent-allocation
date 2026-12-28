using System.ComponentModel;
using FluentAllocation.ViewModels;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace FluentAllocation.Controls
{
    // one cell of a DataTable row; reused for another cell when its row is recycled, so it follows its cell by hand
    public sealed partial class DataTableCell : UserControl
    {
        private TableCell? _cell;
        private bool _pointerOver;
        private bool _pressed;
        private bool _marked;

        public DataTableCell()
        {
            InitializeComponent();
            Label.Margin = new Thickness(DataTable.TextInset, 0, DataTable.TextInset, 0);
            Label.FontSize = DataTable.TextSize;
        }

        public void Show(TableCell? cell, TableColumn? column)
        {
            Label.HorizontalAlignment = column?.AlignRight == true ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            VisualStateManager.GoToState(this, column?.IsReadOnly == true ? "Counted" : "Typed", false);

            if (ReferenceEquals(cell, _cell)) return;

            // a cell element the repeater moves away from under the pointer gets no PointerExited; given another
            // cell, it starts without hover, press and mark
            _pointerOver = _pressed = _marked = false;
            UpdatePointer();
            if (_cell != null) _cell.PropertyChanged -= Cell_PropertyChanged;
            _cell = cell;
            if (_cell != null) _cell.PropertyChanged += Cell_PropertyChanged;
            Update();
        }

        private void Cell_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Update();

        private void Cell_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            _pointerOver = true;
            UpdatePointer();
        }

        private void Cell_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _pointerOver = _pressed = false;
            UpdatePointer();
        }

        // marks the press only; the table handles it for the cells
        private void Cell_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            _pressed = true;
            UpdatePointer();
        }

        // the table captures the pointer on a press, so the release reaches the cell through the table, with
        // whether the pointer is over it now
        public void Release(bool pointerOver)
        {
            _pressed = false;
            _pointerOver = pointerOver;
            UpdatePointer();
        }

        // the current cell of the table
        public void SetMarked(bool marked)
        {
            if (_marked == marked) return;
            _marked = marked;
            UpdatePointer();
        }

        private void UpdatePointer()
        {
            string state = _pressed ? "Pressed" : _marked ? (_pointerOver ? "MarkedPointerOver" : "Marked") : _pointerOver ? "PointerOver" : "Normal";
            VisualStateManager.GoToState(this, state, false);
        }

        private void Update()
        {
            Label.Text = _cell?.Text ?? string.Empty;
            VisualStateManager.GoToState(this, _cell?.Severity switch
            {
                CellSeverity.Error => "Error",
                CellSeverity.Warning => "Warning",
                _ => "NoProblem"
            }, false);
            ToolTipService.SetToolTip(this, _cell?.Problem);
        }
    }
}
