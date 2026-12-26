using System.ComponentModel;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // one cell of a DataTable row; reused for another cell when its row is recycled, so it follows its cell by hand
    public sealed partial class DataTableCell : UserControl
    {
        private TableCell? _cell;

        public DataTableCell()
        {
            InitializeComponent();
            Label.Margin = new Thickness(DataTable.TextInset, 0, DataTable.TextInset, 0);
            Label.FontSize = DataTable.TextSize;
        }

        public void Show(TableCell? cell)
        {
            if (ReferenceEquals(cell, _cell)) return;
            if (_cell != null) _cell.PropertyChanged -= Cell_PropertyChanged;
            _cell = cell;
            if (_cell != null) _cell.PropertyChanged += Cell_PropertyChanged;
            Update();
        }

        private void Cell_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Update();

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
