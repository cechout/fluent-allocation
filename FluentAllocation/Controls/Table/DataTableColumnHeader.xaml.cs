using System;
using System.ComponentModel;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace FluentAllocation.Controls
{
    // the header of one DataTable column
    public sealed partial class DataTableColumnHeader : UserControl
    {
        private readonly DataTable _owner;
        private (TableColumn? Column, TableSortDirection Direction) _sortBefore; // the sort before a double click
        private long _lastClick = long.MinValue / 2;

        private const long DoubleClickTime = 500; // ms, the Windows default

        public DataTableColumnHeader(DataTable owner, TableColumn column, int index)
        {
            InitializeComponent();
            // the whole title while it is cut short
            Title.IsTextTrimmedChanged += (_, _) => UpdateTitleTip();
            Title.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) => UpdateTitleTip());
            _owner = owner;
            Column = column;
            Title.FontSize = DataTable.TextSize;
            RenameBox.FontSize = DataTable.TextSize;
            Grip.CurrentWidth = () => owner.ColumnWidth(index);
            Grip.Resize = width => owner.ResizeColumn(index, width);
            Grip.Ended = owner.EndResize;
            Grip.Visibility = owner.CanResize(index) && !owner.LabelsOnly ? Visibility.Visible : Visibility.Collapsed;

            // under the header over all groups the title is a label: in place, but with no button and no menu
            if (owner.LabelsOnly)
            {
                SortButton.IsHitTestVisible = false;
                MenuButton.Opacity = 0;
                MenuButton.IsHitTestVisible = false;
                AutomationProperties.SetAccessibilityView(MenuButton, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            }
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
            Title.Text = Column.Header;
            AutomationProperties.SetName(SortButton, $"Sort by {Column.Header}");
            AutomationProperties.SetName(MenuButton, $"{Column.Header} options");
            SortIcon.Visibility = Column.SortDirection == TableSortDirection.None ? Visibility.Collapsed : Visibility.Visible;
            SortIcon.Glyph = Column.SortDirection == TableSortDirection.Descending ? "\uE74B" : "\uE74A"; // down, up
            MenuIcon.Visibility = Column.IsFiltered ? Visibility.Collapsed : Visibility.Visible;
            FilterIcon.Visibility = Column.IsFiltered ? Visibility.Visible : Visibility.Collapsed;
            SortPanel.InvalidateMeasure(); // the panel sizes the title by the arrow
        }

        // the first click of a pair remembers the sort, so a double click that renames can put it back
        private void SortButton_Click(object sender, RoutedEventArgs e)
        {
            long now = Environment.TickCount64;
            if (now - _lastClick > DoubleClickTime) _sortBefore = _owner.SortState();
            _lastClick = now;
            _owner.SortFromHeader(Column);
        }

        private void SortButton_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (!_owner.CanRename(Column)) return;
            _owner.RestoreSort(_sortBefore);
            BeginRename();
            e.Handled = true;
        }


        // === renaming ===

        // the title becomes a text box; Enter renames, Esc keeps the name, and leaving it renames too
        public void BeginRename()
        {
            RenameBox.Text = Column.Header;
            RenameBox.Visibility = Visibility.Visible;
            SortButton.Visibility = Visibility.Collapsed;
            MenuButton.Visibility = Visibility.Collapsed;
            RenameBox.UpdateLayout(); // a control that was collapsed takes no focus before its first layout
            RenameBox.Focus(FocusState.Programmatic);
            RenameBox.SelectAll();
        }

        private void RenameBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter) EndRename(true);
            else if (e.Key == VirtualKey.Escape) EndRename(false);
            else return;
            e.Handled = true;
        }

        private void RenameBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (RenameBox.Visibility == Visibility.Visible && !RenameProblem.IsOpen) EndRename(true);
        }

        // a name the table cannot take keeps the box open with the reason under it
        private void EndRename(bool rename)
        {
            string? problem = rename ? _owner.RenameColumn(Column, RenameBox.Text) : null;
            if (problem != null)
            {
                RenameProblem.Subtitle = problem;
                RenameProblem.IsOpen = true;
                RenameBox.Focus(FocusState.Programmatic);
                return;
            }
            RenameProblem.IsOpen = false;
            RenameBox.Visibility = Visibility.Collapsed;
            SortButton.Visibility = Visibility.Visible;
            MenuButton.Visibility = Visibility.Visible;
            _owner.FocusTable();
        }

        private void MenuButton_Click(object sender, RoutedEventArgs e) => _owner.ShowColumnMenu(Column, MenuButton, this);

        private void UpdateTitleTip() => ToolTipService.SetToolTip(SortButton, Title.IsTextTrimmed ? Title.Text : null);
    }
}
