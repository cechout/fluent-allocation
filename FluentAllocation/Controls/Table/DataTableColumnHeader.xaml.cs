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

        public DataTableColumnHeader(DataTable owner, TableColumn column, int index)
        {
            InitializeComponent();
            _owner = owner;
            Column = column;
            Title.Text = column.Header;
            Title.FontSize = DataTable.TextSize;
            AutomationProperties.SetName(SortButton, $"Sort by {column.Header}");
            AutomationProperties.SetName(MenuButton, $"{column.Header} options");
            Grip.CurrentWidth = () => owner.ColumnWidth(index);
            Grip.Resize = width => owner.ResizeColumn(index, width);
            Grip.Ended = owner.EndResize;
            Grip.Visibility = owner.CanResize(index) ? Visibility.Visible : Visibility.Collapsed;
            // the Unloaded of an old place can arrive after the Loaded of a new one (the table moving into its expander
            // as a file opens), so subscribe at most once and drop the handler only while really not loaded
            Loaded += (_, _) =>
            {
                column.PropertyChanged -= Column_PropertyChanged;
                column.PropertyChanged += Column_PropertyChanged;
                Update();
            };
            Unloaded += (_, _) =>
            {
                if (!IsLoaded) column.PropertyChanged -= Column_PropertyChanged;
            };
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
            SortPanel.InvalidateMeasure(); // the panel sizes the title by the arrow
        }

        private void SortButton_Click(object sender, RoutedEventArgs e) => _owner.SortFromHeader(Column);

        private void MenuButton_Click(object sender, RoutedEventArgs e) => _owner.ShowColumnMenu(Column, MenuButton, this);
    }
}
