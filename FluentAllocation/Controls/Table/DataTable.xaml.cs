using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using FluentAllocation.ViewModels;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;

namespace FluentAllocation.Controls
{
    // an editable table in the look of the lists of the app, built for the participants and options of a project:
    // rows of text, a check box per row, sort, filter, one editor over the current cell, a selected block to copy,
    // paste or clear; everything but the drawing lives in its TableModel
    public sealed partial class DataTable : UserControl
    {
        // === sizes ===

        // first cut, from the sensor list of Fluent Sensors: a 32 high check box with 2 above and below
        public const double RowHeight = 36;
        public const double HeaderHeight = 32;
        public const double CheckColumnWidth = 44; // 12, the 20 wide box, 12
        public const double MinColumnWidth = 64;
        public const double TextInset = 12; // the text of a cell from its left edge, as in the headers
        public const double TextSize = 12; // caption


        // === fields ===

        private TableModel? _model;
        private double[] _widths = [];
        private readonly Dictionary<TableColumn, double> _draggedWidths = []; // columns the user sized by hand
        private readonly HashSet<DataTableRow> _shownRows = [];

        // the current cell and the other corner of the selected block, as places on screen; -1 while there is none
        private int _row = -1;
        private int _column = -1;
        private int _anchorRow = -1;
        private int _anchorColumn = -1;

        private bool _selecting; // the pointer drags a block
        private bool _editing;
        private TableCell? _editedCell;


        public DataTable()
        {
            InitializeComponent();
            HeaderRow.Height = HeaderHeight;
            HeaderCheckColumn.Width = new GridLength(CheckColumnWidth);
            HeaderCells.Owner = this;
            TextEditor.FontSize = TextSize;
            ChoiceEditor.FontSize = TextSize;
            SizeChanged += (_, _) => UpdateWidths();
            CharacterReceived += DataTable_CharacterReceived;
        }


        // === model ===

        public TableModel? Model
        {
            get => _model;
            set
            {
                if (_model != null)
                {
                    _model.ColumnsChanged -= Rebuild;
                    _model.VisibleRows.CollectionChanged -= VisibleRows_CollectionChanged;
                    _model.PropertyChanged -= Model_PropertyChanged;
                }
                _model = value;
                if (_model != null)
                {
                    _model.ColumnsChanged += Rebuild;
                    _model.VisibleRows.CollectionChanged += VisibleRows_CollectionChanged;
                    _model.PropertyChanged += Model_PropertyChanged;
                }
                Rebuild();
            }
        }

        // the current cell, for the page that walks the problems from it
        public int CurrentRow => _row;

        public int CurrentColumn => _column;

        private TableRange Range => TableRange.Between(_anchorRow, _anchorColumn, _row, _column);

        private bool HasCurrent => _model != null && _row >= 0 && _row < _model.VisibleRows.Count && _column >= 0 && _column < _model.VisibleColumns.Count;

        // the columns changed: new headers, and every row builds its cells again
        private void Rebuild()
        {
            CancelEdit();
            HeaderCells.Children.Clear();
            if (_model != null)
            {
                for (int index = 0; index < _model.VisibleColumns.Count; index++)
                {
                    HeaderCells.Children.Add(new DataTableColumnHeader(this, _model.VisibleColumns[index], index, isLast: index == _model.VisibleColumns.Count - 1));
                }
            }
            RowsRepeater.ItemsSource = null;
            RowsRepeater.ItemsSource = _model?.VisibleRows;
            AllCheck.IsChecked = _model?.AllChecked ?? false;
            _row = _column = _anchorRow = _anchorColumn = -1;
            UpdateWidths();
        }

        private void VisibleRows_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            // a refresh puts other rows on the same places, so the current cell goes
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                CancelEdit();
                _row = _column = _anchorRow = _anchorColumn = -1;
            }
            else if (!HasCurrent)
            {
                _row = _anchorRow = Math.Min(_row, (_model?.VisibleRows.Count ?? 0) - 1);
            }
            UpdateOverlay();
        }

        private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TableModel.AllChecked)) AllCheck.IsChecked = _model?.AllChecked;
        }

        private void RowsRepeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
        {
            if (args.Element is not DataTableRow row || _model == null) return;
            row.Show(this, _model.VisibleRows[args.Index], _model.VisibleColumns);
            _shownRows.Add(row);
        }

        private void RowsRepeater_ElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
        {
            if (args.Element is not DataTableRow row) return;
            row.Show(this, null, []);
            _shownRows.Remove(row);
        }


        // === column widths ===

        public double ColumnWidth(int index) => index >= 0 && index < _widths.Length ? _widths[index] : 0;

        private double ColumnLeft(int index)
        {
            double x = CheckColumnWidth;
            for (int column = 0; column < index && column < _widths.Length; column++) x += _widths[column];
            return x;
        }

        public void ResizeColumn(int index, double width)
        {
            if (_model == null || index >= _model.VisibleColumns.Count) return;
            _draggedWidths[_model.VisibleColumns[index]] = Math.Max(MinColumnWidth, width);
            UpdateWidths();
        }

        // a column the user sized keeps its width; the others share what is left by their weight, never below the
        // floor, and once the floors do not fit the table scrolls sideways
        private void UpdateWidths()
        {
            IReadOnlyList<TableColumn> columns = _model?.VisibleColumns ?? [];
            double available = Math.Max(0, ActualWidth - CheckColumnWidth);
            double spare = available - columns.Where(_draggedWidths.ContainsKey).Sum(column => _draggedWidths[column]);
            double weights = columns.Where(column => !_draggedWidths.ContainsKey(column)).Sum(column => column.Weight);

            _widths = [.. columns.Select(column => _draggedWidths.TryGetValue(column, out double width)
                ? width
                : Math.Max(MinColumnWidth, Math.Floor(weights > 0 ? spare * column.Weight / weights : MinColumnWidth)))];

            // the floors leave a few pixels over; the last column takes them, so the rows end on the edge
            double left = available - _widths.Sum();
            if (_widths.Length > 0 && left > 0) _widths[^1] += left;

            Sheet.Width = Math.Max(ActualWidth, CheckColumnWidth + _widths.Sum());
            HeaderCells.InvalidateMeasure();
            foreach (DataTableRow row in _shownRows) row.Relayout();
            UpdateOverlay();
        }


        // === pointer ===

        // the cell under a point of the rows; column -1 is the check column, row past the end means no row
        private (int Row, int Column) HitTest(Point point)
        {
            int row = (int)Math.Floor(point.Y / RowHeight);
            if (point.X < CheckColumnWidth) return (row, -1);
            double x = CheckColumnWidth;
            for (int column = 0; column < _widths.Length; column++)
            {
                x += _widths[column];
                if (point.X < x) return (row, column);
            }
            return (row, _widths.Length - 1);
        }

        private void Body_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (_model == null) return;
            (int row, int column) = HitTest(e.GetCurrentPoint(Body).Position);
            if (row < 0 || row >= _model.VisibleRows.Count) return;

            CommitEdit();
            Focus(FocusState.Pointer);
            e.Handled = true;

            // the check column ticks the row, as its box does
            if (column < 0)
            {
                _model.VisibleRows[row].IsChecked = !_model.VisibleRows[row].IsChecked;
                return;
            }

            MoveTo(row, column, extend: IsDown(VirtualKey.Shift));
            _selecting = Body.CapturePointer(e.Pointer);
        }

        private void Body_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!_selecting || _model == null) return;
            (int row, int column) = HitTest(e.GetCurrentPoint(Body).Position);
            MoveTo(Math.Clamp(row, 0, _model.VisibleRows.Count - 1), Math.Max(0, column), extend: true);
        }

        private void Body_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (!_selecting) return;
            _selecting = false;
            Body.ReleasePointerCapture(e.Pointer);
        }

        private void Body_PointerCaptureLost(object sender, PointerRoutedEventArgs e) => _selecting = false;

        private void Body_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (_model == null) return;
            (int row, int column) = HitTest(e.GetPosition(Body));
            if (row < 0 || row >= _model.VisibleRows.Count || column < 0) return;
            MoveTo(row, column);
            BeginEdit(null);
            e.Handled = true;
        }

        private void AllCheck_Click(object sender, RoutedEventArgs e) => _model?.CheckAll(_model.AllChecked != true);


        // === keyboard ===

        protected override void OnKeyDown(KeyRoutedEventArgs e)
        {
            base.OnKeyDown(e);
            if (_editing || _model == null || e.Handled) return;

            bool shift = IsDown(VirtualKey.Shift);
            bool control = IsDown(VirtualKey.Control);
            int lastRow = _model.VisibleRows.Count - 1;
            int lastColumn = _model.VisibleColumns.Count - 1;
            if (lastRow < 0 || lastColumn < 0) return;

            // the first key a table gets without a current cell starts at the top left
            if (!HasCurrent && e.Key is VirtualKey.Up or VirtualKey.Down or VirtualKey.Left or VirtualKey.Right or VirtualKey.Tab or VirtualKey.Enter or VirtualKey.F2)
            {
                MoveTo(0, 0);
                e.Handled = true;
                return;
            }

            int page = Math.Max(1, (int)(BodyScroller.ViewportHeight / RowHeight) - 1);
            e.Handled = true;
            switch (e.Key)
            {
                case VirtualKey.Up: MoveTo(control ? 0 : _row - 1, _column, shift); break;
                case VirtualKey.Down: MoveTo(control ? lastRow : _row + 1, _column, shift); break;
                case VirtualKey.Left: MoveTo(_row, control ? 0 : _column - 1, shift); break;
                case VirtualKey.Right: MoveTo(_row, control ? lastColumn : _column + 1, shift); break;
                case VirtualKey.PageUp: MoveTo(_row - page, _column, shift); break;
                case VirtualKey.PageDown: MoveTo(_row + page, _column, shift); break;
                case VirtualKey.Home: MoveTo(control ? 0 : _row, 0, shift); break;
                case VirtualKey.End: MoveTo(control ? lastRow : _row, lastColumn, shift); break;
                case VirtualKey.Tab: MoveByTab(shift); break;
                case VirtualKey.Enter: MoveTo(_row + (shift ? -1 : 1), _column); break;
                case VirtualKey.F2: BeginEdit(null); break;
                case VirtualKey.Escape: MoveTo(_row, _column); break;
                case VirtualKey.Delete or VirtualKey.Back when HasCurrent: _model.Clear(Range); break;
                case VirtualKey.Space when HasCurrent: ToggleChecks(); break;
                case VirtualKey.A when control: SelectBlock(0, 0, lastRow, lastColumn); break;
                case VirtualKey.C when control && HasCurrent: Copy(); break;
                case VirtualKey.X when control && HasCurrent: Copy(); _model.Clear(Range); break;
                case VirtualKey.V when control: Paste(); break;
                default: e.Handled = false; break;
            }
        }

        // typing on a cell replaces its text, the way a spreadsheet does
        private void DataTable_CharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs args)
        {
            if (_editing || !HasCurrent || char.IsControl(args.Character) || args.Character == ' ' || IsDown(VirtualKey.Control)) return;
            BeginEdit(args.Character.ToString());
            args.Handled = true;
        }

        // Tab walks the cells to the right and on into the next row; Shift+Tab walks back
        private void MoveByTab(bool backwards)
        {
            if (_model == null) return;
            int columns = _model.VisibleColumns.Count;
            int place = Math.Clamp(_row * columns + _column + (backwards ? -1 : 1), 0, _model.VisibleRows.Count * columns - 1);
            MoveTo(place / columns, place % columns);
        }

        private void ToggleChecks()
        {
            if (_model == null) return;
            TableRange range = Range;
            bool value = !_model.VisibleRows[_row].IsChecked;
            for (int row = range.Top; row <= range.Bottom; row++) _model.VisibleRows[row].IsChecked = value;
        }

        private static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);


        // === current cell and block ===

        // moves the current cell; extend keeps the other corner, so the block between them is selected
        private void MoveTo(int row, int column, bool extend = false)
        {
            if (_model == null || _model.VisibleRows.Count == 0 || _model.VisibleColumns.Count == 0) return;
            _row = Math.Clamp(row, 0, _model.VisibleRows.Count - 1);
            _column = Math.Clamp(column, 0, _model.VisibleColumns.Count - 1);
            if (!extend || _anchorRow < 0)
            {
                _anchorRow = _row;
                _anchorColumn = _column;
            }
            UpdateOverlay();
            ScrollIntoView(_row, _column);
        }

        private void SelectBlock(int anchorRow, int anchorColumn, int row, int column)
        {
            MoveTo(anchorRow, anchorColumn);
            MoveTo(row, column, extend: true);
        }

        // puts the current cell on a cell and the focus into the table, for the problem bar
        public void Select(int row, int column)
        {
            CommitEdit();
            MoveTo(row, column);
            Focus(FocusState.Programmatic);
        }

        // starts typing into a cell of a row, for a row just added
        public void EditCell(TableRow row, int column)
        {
            int index = _model?.VisibleRows.IndexOf(row) ?? -1;
            if (index < 0) return;
            MoveTo(index, column);
            BeginEdit(null);
        }

        private void UpdateOverlay()
        {
            if (!HasCurrent)
            {
                RangeFill.Visibility = Visibility.Collapsed;
                CurrentFrame.Visibility = Visibility.Collapsed;
                return;
            }

            TableRange range = Range;
            RangeFill.Visibility = range.IsSingleCell ? Visibility.Collapsed : Visibility.Visible;
            Place(RangeFill, ColumnLeft(range.Left), range.Top * RowHeight,
                ColumnLeft(range.Right) + ColumnWidth(range.Right) - ColumnLeft(range.Left), (range.Bottom - range.Top + 1) * RowHeight - 1);

            CurrentFrame.Visibility = _editing ? Visibility.Collapsed : Visibility.Visible;
            Place(CurrentFrame, ColumnLeft(_column), _row * RowHeight, ColumnWidth(_column), RowHeight);
        }

        private void ScrollIntoView(int row, int column)
        {
            double top = row * RowHeight;
            if (top < BodyScroller.VerticalOffset) BodyScroller.ChangeView(null, top, null, true);
            else if (top + RowHeight > BodyScroller.VerticalOffset + BodyScroller.ViewportHeight) BodyScroller.ChangeView(null, top + RowHeight - BodyScroller.ViewportHeight, null, true);

            double left = ColumnLeft(column), right = left + ColumnWidth(column);
            if (left - CheckColumnWidth < HorizontalScroller.HorizontalOffset) HorizontalScroller.ChangeView(left - CheckColumnWidth, null, null, true);
            else if (right > HorizontalScroller.HorizontalOffset + HorizontalScroller.ViewportWidth) HorizontalScroller.ChangeView(right - HorizontalScroller.ViewportWidth, null, null, true);
        }

        private static void Place(FrameworkElement element, double left, double top, double width, double height)
        {
            Canvas.SetLeft(element, left);
            Canvas.SetTop(element, top);
            element.Width = Math.Max(0, width);
            element.Height = Math.Max(0, height);
        }


        // === editing ===

        // one editor over the current cell: a text box, or for a column with choices a box that suggests them;
        // typed starts it with that text instead of the text of the cell
        private void BeginEdit(string? typed)
        {
            if (!HasCurrent || _model == null) return;
            CommitEdit();
            MoveTo(_row, _column);

            TableColumn column = _model.VisibleColumns[_column];
            _editedCell = _model.CellAt(_row, _column);
            string text = typed ?? _editedCell.Text;
            Control editor = column.Kind == TableColumnKind.Choice ? ChoiceEditor : TextEditor;

            // 1 in from the sides, so the text of the editor stands where the text of the cell stood
            Place(editor, ColumnLeft(_column) + 1, _row * RowHeight + 2, ColumnWidth(_column) - 2, RowHeight - 4);
            AutomationProperties.SetName(editor, column.Header);
            _editing = true;
            editor.Visibility = Visibility.Visible;
            UpdateOverlay();
            editor.UpdateLayout(); // a control that was collapsed takes no focus before its first layout

            if (editor == TextEditor)
            {
                TextEditor.Text = text;
                TextEditor.Focus(FocusState.Programmatic);
                if (typed != null) TextEditor.Select(text.Length, 0);
                else TextEditor.SelectAll();
            }
            else
            {
                ChoiceEditor.Text = text;
                ChoiceEditor.ItemsSource = Suggestions(column, typed == null ? string.Empty : text);
                ChoiceEditor.Focus(FocusState.Programmatic);
                if (FindTextBox(ChoiceEditor) is TextBox box)
                {
                    if (typed != null) box.Select(text.Length, 0);
                    else box.SelectAll();
                }
                ChoiceEditor.IsSuggestionListOpen = true;
            }
        }

        private void CommitEdit()
        {
            if (!_editing) return;
            string text = TextEditor.Visibility == Visibility.Visible ? TextEditor.Text : ChoiceEditor.Text;
            EndEdit();
            if (_editedCell != null) _editedCell.Text = text;
            _editedCell = null;
        }

        private void CancelEdit()
        {
            if (!_editing) return;
            EndEdit();
            _editedCell = null;
        }

        private void EndEdit()
        {
            _editing = false;
            ChoiceEditor.IsSuggestionListOpen = false;
            TextEditor.Visibility = Visibility.Collapsed;
            ChoiceEditor.Visibility = Visibility.Collapsed;
            Focus(FocusState.Programmatic);
            UpdateOverlay();
        }

        private void Editor_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            bool shift = IsDown(VirtualKey.Shift);
            switch (e.Key)
            {
                case VirtualKey.Enter:
                    CommitEdit();
                    MoveTo(_row + (shift ? -1 : 1), _column);
                    e.Handled = true;
                    break;
                case VirtualKey.Tab:
                    CommitEdit();
                    MoveByTab(shift);
                    e.Handled = true;
                    break;
                case VirtualKey.Escape when ReferenceEquals(sender, ChoiceEditor) && ChoiceEditor.IsSuggestionListOpen:
                    ChoiceEditor.IsSuggestionListOpen = false;
                    e.Handled = true;
                    break;
                case VirtualKey.Escape:
                    CancelEdit();
                    e.Handled = true;
                    break;
            }
        }

        // focus that leaves the editor for somewhere else keeps what was typed
        private void Editor_LostFocus(object sender, RoutedEventArgs e)
        {
            if (!_editing) return;
            if (ReferenceEquals(sender, ChoiceEditor) && ChoiceEditor.FocusState != FocusState.Unfocused) return;
            CommitEdit();
        }

        private void ChoiceEditor_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput || !_editing || _model == null || !HasCurrent) return;
            sender.ItemsSource = Suggestions(_model.VisibleColumns[_column], sender.Text);
            sender.IsSuggestionListOpen = true;
        }

        // a suggestion picked with the pointer is taken at once
        private void ChoiceEditor_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            if (args.ChosenSuggestion is not string chosen) return;
            sender.Text = chosen;
            CommitEdit();
        }

        private static TextBox? FindTextBox(DependencyObject parent)
        {
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, index);
                if (child is TextBox box) return box;
                if (FindTextBox(child) is TextBox inner) return inner;
            }
            return null;
        }

        private static List<string> Suggestions(TableColumn column, string typed)
        {
            return [.. column.Choices.Where(choice => choice.Contains(typed.Trim(), StringComparison.CurrentCultureIgnoreCase))];
        }


        // === clipboard ===

        private void Copy()
        {
            if (_model == null) return;
            var package = new DataPackage();
            package.SetText(_model.Copy(Range));
            Clipboard.SetContent(package);
        }

        // pastes from the current cell, or from the top left without one, and selects what was written
        private async void Paste()
        {
            if (_model == null) return;
            DataPackageView content = Clipboard.GetContent();
            if (!content.Contains(StandardDataFormats.Text)) return;
            string text = await content.GetTextAsync();

            TableRange written = _model.Paste(Math.Max(0, _row), Math.Max(0, _column), text);
            SelectBlock(written.Bottom, written.Right, written.Top, written.Left);
        }


        // === column menu ===

        public void SortFromHeader(TableColumn column)
        {
            CommitEdit();
            _model?.CycleSort(column);
        }

        // sort, filter and hide, from the button at the right of a header; constrained to the window, since a menu in
        // a popup window of its own shows the busy cursor until the pointer moves
        public void ShowColumnMenu(TableColumn column, FrameworkElement button, FrameworkElement header)
        {
            if (_model == null) return;
            CommitEdit();
            TableModel model = _model;

            var menu = new MenuFlyout { ShouldConstrainToRootBounds = true };
            menu.Items.Add(Item("Sort ascending", "\uE74A", () => model.Sort(column, TableSortDirection.Ascending)));
            menu.Items.Add(Item("Sort descending", "\uE74B", () => model.Sort(column, TableSortDirection.Descending)));
            menu.Items.Add(Item("Clear sort", null, () => model.Sort(column, TableSortDirection.None), column.SortDirection != TableSortDirection.None));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Item("Filter", "\uE71C", () => ShowFilter(column, header)));
            menu.Items.Add(Item("Clear filter", null, () => model.SetFilter(column, null), column.IsFiltered));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Item("Hide column", null, () => column.IsVisible = false, model.VisibleColumns.Count > 1));
            menu.ShowAt(button, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight });
        }

        private void ShowFilter(TableColumn column, FrameworkElement header)
        {
            if (_model == null) return;
            TableModel model = _model;
            var panel = new ColumnFilterPanel(model.FilterValues(column));
            var flyout = new Flyout { Content = panel, ShouldConstrainToRootBounds = true };
            panel.Apply = values => model.SetFilter(column, values);
            panel.Close = flyout.Hide;
            flyout.ShowAt(header, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
        }

        private static MenuFlyoutItem Item(string text, string? glyph, Action action, bool isEnabled = true)
        {
            var item = new MenuFlyoutItem { Text = text, IsEnabled = isEnabled };
            if (glyph != null) item.Icon = new FontIcon { Glyph = glyph };
            item.Click += (_, _) => action();
            return item;
        }
    }
}
