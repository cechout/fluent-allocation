using System.ComponentModel;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // the header of one DataTable column
    public sealed partial class DataTableColumnHeader : UserControl
    {
        private readonly DataTable _owner;

        public DataTableColumnHeader(DataTable owner, TableColumn column, int index, bool isLast)
        {
            InitializeComponent();
            _owner = owner;
            Column = column;
            Title.Text = column.Header;
            Title.FontSize = DataTable.TextSize;
            Separator.Visibility = isLast ? Visibility.Collapsed : Visibility.Visible; // no line on the outer edge
            AutomationProperties.SetName(SortButton, $"Sort by {column.Header}");
            AutomationProperties.SetName(MenuButton, $"{column.Header} options");
            Grip.CurrentWidth = () => owner.ColumnWidth(index);
            Grip.Resize = width => owner.ResizeColumn(index, width);
            Loaded += (_, _) =>
            {
                column.PropertyChanged += Column_PropertyChanged;
                Update();
            };
            Unloaded += (_, _) => column.PropertyChanged -= Column_PropertyChanged;
            Update();
        }

        public TableColumn Column { get; }

        private void Column_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Update();

        private void Update()
        {
            SortIcon.Visibility = Column.SortDirection == TableSortDirection.None ? Visibility.Collapsed : Visibility.Visible;
            SortIcon.Glyph = Column.SortDirection == TableSortDirection.Descending ? "\uE74B" : "\uE74A"; // down, up
            MenuIcon.Visibility = Column.IsFiltered ? Visibility.Collapsed : Visibility.Visible;
            FilterIcon.Visibility = Column.IsFiltered ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SortButton_Click(object sender, RoutedEventArgs e) => _owner.SortFromHeader(Column);

        private void MenuButton_Click(object sender, RoutedEventArgs e) => _owner.ShowColumnMenu(Column, MenuButton, this);
    }
}
