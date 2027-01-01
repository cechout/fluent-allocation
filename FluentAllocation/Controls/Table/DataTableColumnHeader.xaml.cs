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
    // the column header of one column:
    // - sort-button: a click sorts by the column, a double click renames it where it can be renamed
    // - menu-button: opens the menu of the column
    // - resize grip: hands its drag to the table
    // - rename box: takes a new column title
    public sealed partial class DataTableColumnHeader : UserControl
    {
        private readonly DataTable _owner;
        private (TableColumn? Column, TableSortDirection Direction) _sortBefore; // the sort before a double click
        private long _lastClick = long.MinValue / 2; // when the sort-button was clicked last, in ms
        private bool _pointerIn; // the pointer is over the column header of this column
        private bool _menuOpen;

        // ms two clicks may lie apart to be a double click, as set in Windows
        private static readonly long DoubleClickTime = GetDoubleClickTime();

        // https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-getdoubleclicktime
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();

        // sort-button padding; beside the column title, so the title stands on the text of the cells:
        // margin 4 + border 1 + 7 = 12, which is DataTable.TextInset
        private const double TitlePadding = 7;

        public DataTableColumnHeader(DataTable owner, TableColumn column, int index)
        {
            InitializeComponent();
            // the sort-button shows the whole column title as its tooltip while the column title is cut short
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

            // under the column header over every group the column title is a label: in place, but with no button and
            // no menu, so it always takes the whole width
            if (owner.LabelsOnly) SortButton.IsHitTestVisible = false;

            // the Unloaded of an old place can arrive after the Loaded of a new one (the table moving into its expander
            // as a file opens), so the handlers are added at most once and dropped only while really not loaded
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


        // === column title and its two buttons ===

        private void Column_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Update(); // the column changed

        // shows the column: its column title, its names for a screen reader, its sort arrow and the glyph of its menu-button
        private void Update()
        {
            Title.Text = Column.Header;
            AutomationProperties.SetName(SortButton, $"Sort by {Column.Header}");
            AutomationProperties.SetName(MenuButton, $"{Column.Header} options");
            SortIcon.Glyph = Column.SortDirection == TableSortDirection.Descending ? "\uE74B" : "\uE74A"; // down, up
            MenuIcon.Visibility = Column.IsFiltered ? Visibility.Collapsed : Visibility.Visible;
            FilterIcon.Visibility = Column.IsFiltered ? Visibility.Visible : Visibility.Collapsed;
            PlaceButtons();
            SortPanel.InvalidateMeasure(); // the panel sizes the column title by the sort arrow
        }

        // a number column follows the side its numbers stand on:
        // right aligned, the column title stands right with its sort arrow at the edge, and the menu-button moves to the left
        private bool IsRight => Column.IsNumber && SettingsService.Instance.NumberAlignment == NumberAlignment.Right;

        // menu-button:
        // shows while the pointer is over the column or its menu is open, and stays while the column is filtered,
        // so a filter that is on is always seen
        //
        // places both buttons as well: the side each stands on, and whether the menu-button lies over the sort arrow
        private void PlaceButtons()
        {
            bool shown = !_owner.LabelsOnly && RenameBox.Visibility == Visibility.Collapsed && (_pointerIn || _menuOpen || Column.IsFiltered);
            MenuButton.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;

            // the sort-button and the menu-button change sides with the numbers; the column title stays 12 in from its edge
            bool right = IsRight;
            Columns.ColumnDefinitions[0].Width = right ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            Columns.ColumnDefinitions[1].Width = right ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            int titleColumn = right ? 1 : 0, menuColumn = right ? 0 : 1;
            SortButton.HorizontalContentAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            SortButton.Padding = right ? new Thickness(4, 0, TitlePadding, 0) : new Thickness(TitlePadding, 0, 4, 0);
            Grid.SetColumn(SortButton, titleColumn);

            // a column that fits its content is as narrow as its column title and sort arrow, so the menu-button lies
            // over the place of the sort arrow and the sort arrow gives way;
            // any other column gives the menu-button its own room
            bool overlays = Column.FitsContent;
            Grid.SetColumn(MenuButton, overlays ? 0 : menuColumn);
            Grid.SetColumnSpan(MenuButton, overlays ? 2 : 1);
            MenuButton.HorizontalAlignment = overlays ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
            MenuButton.Margin = right && !overlays ? new Thickness(4, 0, 0, 0) : new Thickness(0, 0, 4, 0);
            double gap = shown && !overlays ? 0 : 4; // the two buttons touch, each 4 in from its outer edge
            SortButton.Margin = right ? new Thickness(gap, 0, 4, 0) : new Thickness(4, 0, gap, 0);
            // under the menu-button the sort arrow keeps its room, so the column title does not slide under the menu-button
            bool sorted = Column.SortDirection != TableSortDirection.None;
            bool underMenu = shown && overlays;
            SortIcon.Visibility = sorted || underMenu ? Visibility.Visible : Visibility.Collapsed;
            SortIcon.Opacity = underMenu ? 0 : 1;
            // at the right edge the sort arrow stands a step in, so its ink ends where the numbers of the cells end
            SortIcon.Margin = new Thickness(6, 0, right ? 1 : 0, 0);
        }

        // the pointer came over the column: the menu-button shows
        private void Header_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            _pointerIn = true;
            PlaceButtons();
        }

        // the pointer left the column: the menu-button goes, unless its menu is open or the column is filtered
        private void Header_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _pointerIn = false;
            PlaceButtons();
        }


        // === sorting ===

        // sort-button, a click:
        // sorts by the column;
        // the first click of a pair remembers the sort before it, so a double click that renames can put it back
        private void SortButton_Click(object sender, RoutedEventArgs e)
        {
            long now = Environment.TickCount64;
            if (now - _lastClick > DoubleClickTime) _sortBefore = _owner.SortState();
            _lastClick = now;
            _owner.SortFromHeader(Column);
        }

        // sort-button, a double click:
        // puts the sort back and opens the rename box, where the column can be renamed
        private void SortButton_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (!_owner.CanRename(Column)) return;
            _owner.RestoreSort(_sortBefore);
            BeginRename();
            e.Handled = true;
        }


        // === renaming ===

        // rename box:
        // opens over the column title with the name selected;
        // Enter renames, Esc keeps the name, and leaving the rename box renames too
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

        // rename box, a key: Enter renames, Esc keeps the name
        private void RenameBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter) EndRename(true);
            else if (e.Key == VirtualKey.Escape) EndRename(false);
            else return;
            e.Handled = true;
        }

        // rename box, the focus left it: renames, unless the reason a name was not taken shows
        private void RenameBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (RenameBox.Visibility == Visibility.Visible && !RenameProblem.IsOpen) EndRename(true);
        }

        // closes the rename box, with the new name or without;
        // a name the table cannot take keeps the rename box open with the reason under it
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
            PlaceButtons();
            _owner.FocusTable();
        }


        // === column menu ===

        // menu-button:
        // opens the menu of the column, and stays shown until the menu closes
        private void MenuButton_Click(object sender, RoutedEventArgs e)
        {
            if (_owner.ShowColumnMenu(Column, MenuButton, this) is not MenuFlyout menu) return;
            _menuOpen = true;
            menu.Closed += (_, _) =>
            {
                _menuOpen = false;
                PlaceButtons();
            };
        }


        // === private helpers ===

        // sort-button: its tooltip is the whole column title, only while the column title is cut short
        private void UpdateTitleTip() => ToolTipService.SetToolTip(SortButton, Title.IsTextTrimmed ? Title.Text : null);
    }
}
