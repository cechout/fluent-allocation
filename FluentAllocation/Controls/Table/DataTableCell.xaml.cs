using System.ComponentModel;
using FluentAllocation.ViewModels;
using FluentAllocation.ViewModels.Table;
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

        public void Show(TableCell? cell, TableColumn? column)
        {
            Label.HorizontalAlignment = column?.AlignRight == true ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            VisualStateManager.GoToState(this, column?.IsReadOnly == true ? "Counted" : "Typed", false);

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
