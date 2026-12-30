using System;
using System.ComponentModel;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;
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
        private bool _pointerIn; // the pointer is over the header
        private bool _menuOpen;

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

            // under the header over all groups the title is a label: in place, but with no button and no menu, so it
            // always takes the whole width
            if (owner.LabelsOnly) SortButton.IsHitTestVisible = false;
            // the Unloaded of an old place can arrive after the Loaded of a new one (the table moving into its expander
            // as a file opens), so subscribe at most once and drop the handler only while really not loaded
            Loaded += (_, _) =>
            {
                column.PropertyChanged -= Column_PropertyChanged;
                column.PropertyChanged += Column_PropertyChanged;
                SettingsService.Instance.NumberAlignmentChanged -= Update;
                SettingsService.Instance.NumberAlignmentChanged += Update;
                Update();
            };
            Unloaded += (_, _) =>
            {
                if (IsLoaded) return;
                column.PropertyChanged -= Column_PropertyChanged;
                SettingsService.Instance.NumberAlignmentChanged -= Update;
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
            SortIcon.Glyph = Column.SortDirection == TableSortDirection.Descending ? "\uE74B" : "\uE74A"; // down, up
            MenuIcon.Visibility = Column.IsFiltered ? Visibility.Collapsed : Visibility.Visible;
            FilterIcon.Visibility = Column.IsFiltered ? Visibility.Visible : Visibility.Collapsed;
            UpdateMenuButton();
            SortPanel.InvalidateMeasure(); // the panel sizes the title by the arrow
        }

        // a number column follows the side its numbers stand on: right aligned, the title stands right with its arrow
        // at the edge and the menu button moves to the left
        private bool IsRight => Column.IsNumber && SettingsService.Instance.NumberAlignment == NumberAlignment.Right;

        // the menu button shows while the pointer is in the header or its menu is open, and stays while the column is
        // filtered, so a filter that is on is always seen
        private void UpdateMenuButton()
        {
            bool shown = !_owner.LabelsOnly && RenameBox.Visibility == Visibility.Collapsed && (_pointerIn || _menuOpen || Column.IsFiltered);
            MenuButton.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;

            // the title column and the menu column change sides with the numbers; the text stays 12 in from its edge
            bool right = IsRight;
            Columns.ColumnDefinitions[0].Width = right ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            Columns.ColumnDefinitions[1].Width = right ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            int titleColumn = right ? 1 : 0, menuColumn = right ? 0 : 1;
            SortButton.HorizontalContentAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            SortButton.Padding = right ? new Thickness(4, 0, 8, 0) : new Thickness(8, 0, 4, 0);
            Grid.SetColumn(SortButton, titleColumn);

            // a column that fits its content is as narrow as its title and arrow, so the menu button lies over the
            // place of the arrow and the arrow gives way; any other column gives the menu button its own room
            bool overlays = Column.FitsContent;
            Grid.SetColumn(MenuButton, overlays ? 0 : menuColumn);
            Grid.SetColumnSpan(MenuButton, overlays ? 2 : 1);
            MenuButton.HorizontalAlignment = overlays ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
            MenuButton.Margin = right && !overlays ? new Thickness(4, 0, 0, 0) : new Thickness(0, 0, 4, 0);
            double gap = shown && !overlays ? 0 : 4; // the two buttons touch, each 4 in from its outer edge
            SortButton.Margin = right ? new Thickness(gap, 0, 4, 0) : new Thickness(4, 0, gap, 0);
            // under the menu button the arrow keeps its room, so the title does not slide under the button
            bool sorted = Column.SortDirection != TableSortDirection.None;
            bool underMenu = shown && overlays;
            SortIcon.Visibility = sorted || underMenu ? Visibility.Visible : Visibility.Collapsed;
            SortIcon.Opacity = underMenu ? 0 : 1;
        }

        private void Header_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            _pointerIn = true;
            UpdateMenuButton();
        }

        private void Header_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _pointerIn = false;
            UpdateMenuButton();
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
            UpdateMenuButton();
            _owner.FocusTable();
        }

        private void MenuButton_Click(object sender, RoutedEventArgs e)
        {
            if (_owner.ShowColumnMenu(Column, MenuButton, this) is not MenuFlyout menu) return;
            _menuOpen = true;
            menu.Closed += (_, _) =>
            {
                _menuOpen = false;
                UpdateMenuButton();
            };
        }

        private void UpdateTitleTip() => ToolTipService.SetToolTip(SortButton, Title.IsTextTrimmed ? Title.Text : null);
    }
}
