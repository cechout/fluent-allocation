using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using FluentAllocation.Persistence.Services;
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
    // the data table:
    // an editable table in the look of the lists of the app, built for the participants and options of a project
    // - rows: cells of text, with a check box per row
    // - column header: sorts, filters, sizes and renames the columns
    // - editor: one, over the current cell
    // - block of cells: copied, pasted over or cleared; it shows as its rows ticked
    //
    // everything but the drawing lives in its TableModel
    public sealed partial class DataTable : UserControl
    {
        // === constants ===

        // the measures the code calculates with;
        // the one measure the markup sets as it is stands in the resources of DataTable.xaml

        // --- rows and columns ---
        public const double RowHeight = 36; // a row: a 32 high check box with 2 above and below, the line on top
        public const double HeaderHeight = 36;
        public const double CheckColumnWidth = 44; // 12, the 20 wide box, 12
        public const double CheckInset = 12;
        public const double MinColumnWidth = 64;
        public const double TextInset = 12; // the text of a cell from its left edge, as the column titles
        public const double TextSize = 12; // caption

        // what a column needs beside its column title,
        // so a column that fits its content still shows its column title and its sort arrow
        // (the menu-button takes the place of the sort arrow while it shows)
        //
        // the sum of (first cut):
        // - before the column title: margin 4 + border 1 + padding 8 = 13
        // - after the column title: room 5 + menu-button 28 + margin 4 = 37
        public const double HeaderChrome = 50;

        // --- editors ---
        public static readonly Thickness EditorPadding = new(10, 8, 6, 3); // puts the text of an editor on the line of the cell text (first cut)
        public static readonly Thickness ChoicePadding = new(10, 8, 0, 4); // the same for the choice editor (first cut)

        private const string NoChoice = "(none)"; // the first choice of the choice editor, which empties the cell

        // --- auto scroll ---
        // a drag past the edge of the scroll area scrolls the rows on by itself, faster the further out the pointer is:
        // 5 past the edge   → 4 per tick
        // 50 past the edge  → 20 per tick
        // 200 past the edge → 60 per tick
        // (first cut)
        private static readonly TimeSpan AutoScrollInterval = TimeSpan.FromMilliseconds(16);
        private const double AutoScrollMin = 4; // per tick, just past the edge
        private const double AutoScrollMax = 60; // per tick, far out
        private const double AutoScrollFactor = 0.4; // of the distance past the edge, per tick


        // === fields ===

        private TableModel? _model;
        private TableGroup? _group;
        private double[] _widths = []; // the width of each shown column, by its place
        private double[] _fits = []; // the width of each column that fits its content, NaN for a share
        private bool _resizing; // a column edge is dragged; the widths are pixels until it ends
        private bool _showsRows = true;
        private bool _labelsOnly;
        private bool _isStatic;
        private static readonly TextBlock Measurer = new() { FontSize = TextSize }; // measures a text at TextSize (see TextWidth)
        private readonly HashSet<DataTableRow> _shownRows = []; // the rows built right now, by the repeater

        // --- current cell and block ---
        // places in the rows and the shown columns of this table; -1 while there is none
        private int _row = -1;
        private int _column = -1;
        private int _anchorRow = -1; // the other corner of the block
        private int _anchorColumn = -1;
        private (int Row, int Column)? _kept; // the current cell over the reset of an undo

        // --- rows ticked with the pointer ---
        // the way File Explorer selects:
        // - a plain press: marks its cell and keeps the ticks
        // - a drag: drops the ticks and ticks the rows passed over
        // - Shift: ticks from the anchor row to the row pressed, in place of the ticks (with Ctrl: on top of them)
        // - Ctrl: turns the row pressed over and makes it the anchor row; in a drag, turns the rows passed over
        private bool _selecting; // the pointer is down on the rows
        private bool _rowDrag; // the press ticks rows; it ends with no cell marked
        private bool _clickClears; // a press on the current cell takes its mark away, if it stays a click
        private bool _freshDrag; // a plain press keeps the ticks; only once it drags over rows does it tick them fresh
        private int _pressRow = -1; // the cell of the press; a move inside it is no drag
        private int _pressColumn = -1;
        private int _dragFrom = -1; // the row the ticked block reaches from
        private int _dragTop = -1; // the block ticked last, so a move only touches what changed
        private int _dragBottom = -1;
        private bool _dragInverts; // Ctrl: the rows passed over change their tick
        private HashSet<TableRow> _dragBefore = []; // the ticks before the press
        private TableRow? _rowAnchor; // where a Shift click reaches from
        private Point _dragPoint; // the pointer while it drags, in the scroll area around the rows
        private ScrollViewer? _scroller; // the scroll area around the rows, found when it is first needed
        private Microsoft.UI.Dispatching.DispatcherQueueTimer? _autoScroll; // runs while a drag is past the edge of the scroll area
        private int _blockTop = -1; // the rows the block ticked last, so a move only touches what changed
        private int _blockBottom = -1;
        private bool _editing; // an editor is open over the current cell
        private TableCell? _editedCell; // the cell the open editor writes to
        private HashSet<TableRow>? _ticksBefore; // the rows ticked before a block began; the block ticks its rows on top
        private UIElement? _root; // the content of the window, which reports every press


        // === constructor ===

        public DataTable()
        {
            InitializeComponent();
            HeaderRow.Height = HeaderHeight;
            HeaderCheckColumn.Width = new GridLength(CheckColumnWidth);
            AllCheck.Margin = new Thickness(CheckInset, 0, 0, 0);
            HeaderCells.Owner = this;
            TextEditor.FontSize = TextSize;
            TextEditor.Padding = EditorPadding;
            ChoiceEditor.FontSize = TextSize;
            ChoiceEditor.Padding = ChoicePadding;
            NumberEditor.FontSize = TextSize;
            SizeChanged += (_, _) => UpdateWidths();
            CharacterReceived += DataTable_CharacterReceived;
            Loaded += DataTable_Loaded;
            Unloaded += DataTable_Unloaded;
        }


        // === kind ===

        // false for the column header under a top bar:
        // the column titles alone, on no fill, where the columns are sorted, filtered and sized for every table of the model
        public bool ShowsRows
        {
            get => _showsRows;
            set
            {
                _showsRows = value;
                Body.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                HeaderRow.Background = value ? (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"] : null;
                IsTabStop = value;
                ShowRows();
            }
        }

        // true for a table under that column header:
        // its column titles are labels, with no sort-button, no menu-button and no resize grip
        public bool LabelsOnly
        {
            get => _labelsOnly;
            set
            {
                _labelsOnly = value;
                AllCheck.Opacity = value ? 0 : 1; // keeps its room, so the column titles stay where the column header has them
                AllCheck.IsHitTestVisible = !value;
                AutomationProperties.SetAccessibilityView(AllCheck, value ? Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw : Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Content);
                Rebuild();
            }
        }

        // true for a table that is only shown (an example on the "How the Allocation Works" page):
        // - no check column, and its column titles are labels
        // - its cells still hover, and one can be the current cell
        // - no row is ticked and nothing is typed
        public bool IsStatic
        {
            get => _isStatic;
            set
            {
                _isStatic = value;
                HeaderCheckColumn.Width = new GridLength(CheckWidth);
                AllCheck.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
                LabelsOnly = value;
            }
        }

        public double CheckWidth => _isStatic ? 0 : CheckColumnWidth; // the room of the check column, none in a table that is only shown


        // === model ===

        public TableModel? Model
        {
            get => _model;
            set
            {
                if (_model != null)
                {
                    _model.ColumnsChanged -= Rebuild;
                    _model.WidthsChanged -= UpdateWidths;
                    _model.ColumnsDragged -= Model_ColumnsDragged;
                    _model.Edited -= Refit;
                    _model.VisibleRows.CollectionChanged -= VisibleRows_CollectionChanged;
                    _model.RowsReplaced -= Model_RowsReplaced;
                    _model.PropertyChanged -= Model_PropertyChanged;
                }
                _model = value;
                if (_model != null)
                {
                    _model.ColumnsChanged += Rebuild;
                    _model.WidthsChanged += UpdateWidths;
                    _model.ColumnsDragged += Model_ColumnsDragged;
                    _model.Edited += Refit;
                    _model.VisibleRows.CollectionChanged += VisibleRows_CollectionChanged;
                    _model.RowsReplaced += Model_RowsReplaced;
                    _model.PropertyChanged += Model_PropertyChanged;
                }
                Rebuild();
            }
        }

        // the rows of one group:
        // the table shows only them, and its places count from the start of the group
        public TableGroup? Group
        {
            get => _group;
            set
            {
                // the same group with its next rows, after a sort or an edit: only the rows are shown again,
                // the column titles stay as they are
                bool same = _group != null && value != null && _group.Key == value.Key;
                _group = value;
                if (same) ShowRows();
                else Rebuild();
            }
        }

        // the current cell as a place in the visible rows of the model, for the page that walks the problems from it;
        // -1 while there is none
        public int CurrentRow => _row < 0 ? -1 : Base + _row;

        public int CurrentColumn => _column;

        public bool IsEditing => _editing;

        // whether a place in the visible rows of the model is one of the rows of this table
        public bool Holds(int row) => _model != null && row >= Base && row < Base + RowCount;

        private int Base => _group?.Start ?? 0; // where the rows of this table start in the visible rows of the model

        private int RowCount => _group?.Rows.Count ?? _model?.VisibleRows.Count ?? 0;

        private TableRow RowAt(int row) => _group != null ? _group.Rows[row] : _model!.VisibleRows[row];

        private TableCell CellAt(int row, int column) => _model!.CellAt(Base + row, column);

        // a block of this table as places in the visible rows of the model
        private TableRange Shifted(TableRange range) => new(range.Top + Base, range.Left, range.Bottom + Base, range.Right);

        private TableRange Range => TableRange.Between(_anchorRow, _anchorColumn, _row, _column); // the block between the anchor and the current cell

        private bool HasCurrent => _model != null && _row >= 0 && _row < RowCount && _column >= 0 && _column < _model.VisibleColumns.Count;


        // === building ===

        // builds the column titles anew and has every row build its cells again
        // (for a new model, another group or other columns)
        private void Rebuild()
        {
            CancelEdit();
            HeaderCells.Children.Clear();
            if (_model != null)
            {
                for (int index = 0; index < _model.VisibleColumns.Count; index++)
                {
                    HeaderCells.Children.Add(new DataTableColumnHeader(this, _model.VisibleColumns[index], index));
                }
            }
            ShowRows();
            UpdateWidths();
        }

        // hands the rows to the repeater again; an open edit, the current cell and the block go
        private void ShowRows()
        {
            CancelEdit();
            RowsRepeater.ItemsSource = null;
            RowsRepeater.ItemsSource = !_showsRows ? null : _group != null ? _group.Rows : _model?.VisibleRows;
            UpdateAllCheck();
            _row = _column = _anchorRow = _anchorColumn = -1;
            UpdateOverlay();
        }

        // the visible rows of the model changed:
        // - a refresh: other rows stand on the same places, so the current cell goes
        // - rows put back by an undo: they stand where they were, so the current cell comes back once they are all there
        //   (see Model_RowsReplaced)
        // - a row added or removed: the current cell stays, or moves up to the last row where its row is gone
        private void VisibleRows_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                Refit();
                CancelEdit();
                _kept = _model!.IsReplacing && _row >= 0 ? (_row, _column) : null;
                _row = _column = _anchorRow = _anchorColumn = -1;
            }
            else if (!HasCurrent)
            {
                _row = _anchorRow = Math.Min(_row, RowCount - 1);
            }
            UpdateOverlay();
        }

        // every row of an undo is back: the current cell kept over the reset returns to its place
        private void Model_RowsReplaced()
        {
            if (_kept is not (int row, int column)) return;
            _kept = null;
            MoveTo(row, column);
        }

        // the ticks of the model changed: the select-all-box follows
        private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TableModel.AllChecked)) UpdateAllCheck();
        }

        // select-all-box:
        // ticked when every row of this table is, empty when none is, half ticked between
        private void UpdateAllCheck()
        {
            if (_group == null)
            {
                AllCheck.IsChecked = _model != null ? _model.AllChecked : false; // null shows the box half ticked
                return;
            }
            int ticked = _group.Rows.Count(row => row.IsChecked);
            AllCheck.IsChecked = ticked == 0 ? false : ticked == _group.Rows.Count ? true : null;
        }

        // the repeater built or recycled a row: it shows the row of its place, and the mark where it holds the current cell
        private void RowsRepeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
        {
            if (args.Element is not DataTableRow row || _model == null) return;
            row.Show(this, RowAt(args.Index), _model.VisibleColumns);
            row.Mark(HasCurrent && !_editing && args.Index == _row ? _column : -1);
            _shownRows.Add(row);
        }

        // shows every built row again, after the number alignment setting changed
        private void ShowAgain()
        {
            if (_model == null) return;
            foreach (DataTableRow row in _shownRows) row.Reshow(this, _model.VisibleColumns);
        }

        // the repeater took a row back: it lets go of its row
        private void RowsRepeater_ElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
        {
            if (args.Element is not DataTableRow row) return;
            row.Show(this, null, []);
            _shownRows.Remove(row);
        }


        // === column widths ===

        public double ColumnWidth(int index) => index >= 0 && index < _widths.Length ? _widths[index] : 0;

        // the left edge of a shown column, after the check column and the columns before it
        private double ColumnLeft(int index)
        {
            double x = CheckWidth;
            for (int column = 0; column < index && column < _widths.Length; column++) x += _widths[column];
            return x;
        }

        // resize grip, dragged:
        // moves width from a column to the next or back, in pixels, so only the edge between them moves while the
        // pointer is down;
        // neither of the two gets narrower than MinColumnWidth
        // (the shares are worked out once the drag ends, see EndResize)
        public void ResizeColumn(int index, double width)
        {
            if (!CanResize(index) || index >= _widths.Length - 1) return;
            _resizing = true;
            double pair = _widths[index] + _widths[index + 1];
            double left = Math.Clamp(width, MinColumnWidth, Math.Max(MinColumnWidth, pair - MinColumnWidth));
            _widths[index] = left;
            _widths[index + 1] = pair - left;
            ApplyWidths(); // the drag follows the pointer, not the next size change
            _model?.DragColumns(this, _widths);
        }

        // the other tables of the model follow a dragged edge as it moves, where they are as wide as the one dragged
        private void Model_ColumnsDragged(object source, IReadOnlyList<double> widths)
        {
            if (ReferenceEquals(source, this) || widths.Count != _widths.Length || source is not DataTable dragged
                || Math.Abs(dragged.ActualWidth - ActualWidth) > 0.5) return;
            _widths = [.. widths];
            ApplyWidths();
        }

        // resize grip, let go:
        // every column that takes a share takes the one it has on screen, on the scale of the weights it had,
        // so every column keeps growing and shrinking with the window:
        // weights 1 and 1, dragged to 300 and 100 wide → weights 1.5 and 0.5
        // (set at once for every table of the model)
        public void EndResize()
        {
            if (!_resizing || _model == null) return;
            _resizing = false;
            IReadOnlyList<TableColumn> columns = _model.VisibleColumns;
            List<int> shares = [.. Enumerable.Range(0, Math.Min(columns.Count, _widths.Length)).Where(index => !columns[index].FitsContent)];
            double pixels = shares.Sum(index => _widths[index]);
            if (pixels <= 0) return;
            double scale = shares.Sum(index => columns[index].Weight) / pixels;
            _model.SetWeights(shares.ToDictionary(index => columns[index], index => _widths[index] * scale));
        }

        // an edge between two columns that take a share; the last column has no next one to take width from
        public bool CanResize(int index) =>
            _model != null && index + 1 < _model.VisibleColumns.Count
            && !_model.VisibleColumns[index].FitsContent && !_model.VisibleColumns[index + 1].FitsContent;

        // works out the width of every shown column:
        // - a column that fits its content gets the width of its content
        // - the others share the rest by their weight, none below MinColumnWidth
        // 400 wide after the check column, a column that fits at 60, weights 1 and 3 → 60, 85, 255
        // (once the floors do not fit, the table scrolls sideways)
        private void UpdateWidths()
        {
            if (_resizing) return;
            IReadOnlyList<TableColumn> columns = _model?.VisibleColumns ?? [];
            _fits = [.. columns.Select(FitWidth)];
            double available = Math.Max(0, ActualWidth - CheckWidth);
            double shared = Math.Max(0, available - _fits.Where(fit => !double.IsNaN(fit)).Sum());
            double weights = columns.Where(column => !column.FitsContent).Sum(column => column.Weight);

            double[] exact = [.. columns.Select((column, index) => column.FitsContent ? _fits[index]
                : Math.Max(MinColumnWidth, weights > 0 ? shared * column.Weight / weights : MinColumnWidth))];

            // whole pixels by rounding the edges, not each width, so every edge lands where its shares put it and a
            // drag that ends leaves the edges it did not touch where they were:
            // 33.4, 33.4, 33.4 → 33, 34, 33
            _widths = new double[exact.Length];
            double edge = 0, placed = 0;
            for (int index = 0; index < exact.Length; index++)
            {
                edge += exact[index];
                double rounded = Math.Round(edge);
                _widths[index] = rounded - placed;
                placed = rounded;
            }

            // a fraction of the table is left over, or the rounding went past it by less than a pixel; the last
            // column takes the difference, so the rows end on the edge and nothing scrolls sideways for it
            double left = available - _widths.Sum();
            if (_widths.Length > 0 && left > -1) _widths[^1] += left;
            ApplyWidths();
        }

        // lays the column header, the group lines and every built row out at the widths
        private void ApplyWidths()
        {
            IReadOnlyList<TableColumn> columns = _model?.VisibleColumns ?? [];
            Sheet.Width = Math.Max(ActualWidth, CheckWidth + _widths.Sum());
            PlaceGroupLines(columns);
            HeaderCells.Relayout();
            foreach (DataTableRow row in _shownRows) row.Relayout();
            UpdateOverlay();
        }

        // lays the columns out again when a text changed what a column that fits its content needs
        private void Refit()
        {
            IReadOnlyList<TableColumn> columns = _model?.VisibleColumns ?? [];
            if (columns.Count != _fits.Length) return; // a rebuild lays them out anyway
            for (int index = 0; index < columns.Count; index++)
            {
                if (columns[index].FitsContent && FitWidth(columns[index], index) != _fits[index])
                {
                    UpdateWidths();
                    return;
                }
            }
        }

        // the width of a column that fits its content, whichever needs more:
        // - its column title with HeaderChrome
        // - the widest text of every row, filtered or not (so the width holds still), with TextInset on both sides
        //   (measured on the texts with the most characters, 50 of them at most)
        // NaN for a column that takes a share
        private double FitWidth(TableColumn column, int index)
        {
            if (!column.FitsContent || _model == null) return double.NaN;
            double header = HeaderChrome + TextWidth(column.Header);
            int longest = _model.Rows.Count == 0 ? 0 : _model.Rows.Max(row => row.Cells[column.CellIndex].Text.Length);
            double content = _model.Rows.Select(row => row.Cells[column.CellIndex].Text).Where(text => text.Length == longest)
                .Distinct().Take(50).Select(TextWidth).DefaultIfEmpty(0).Max() + 2 * TextInset;
            return Math.Ceiling(Math.Max(header, content));
        }

        private static double TextWidth(string text)
        {
            Measurer.Text = text;
            Measurer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return Measurer.DesiredSize.Width;
        }

        // group lines:
        // one on the left edge of every shown column that starts a group, or follows a hidden one that did;
        // none before the first column
        private void PlaceGroupLines(IReadOnlyList<TableColumn> columns)
        {
            List<double> lefts = [.. Enumerable.Range(1, Math.Max(0, columns.Count - 1))
                .Where(index => _model?.StartsShownGroup(columns[index]) ?? columns[index].StartsGroup).Select(ColumnLeft)];
            foreach (Grid lines in new[] { HeaderGroupLines, BodyGroupLines })
            {
                var template = (DataTemplate)Resources["GroupLineTemplate"];
                while (lines.Children.Count < lefts.Count) lines.Children.Add((UIElement)template.LoadContent());
                while (lines.Children.Count > lefts.Count) lines.Children.RemoveAt(lines.Children.Count - 1);
                for (int index = 0; index < lefts.Count; index++)
                    ((FrameworkElement)lines.Children[index]).Margin = new Thickness(lefts[index], 0, 0, 0);
            }
        }


        // === lifecycle ===

        // the table came into the window:
        // it follows the number alignment setting and every press in the window
        //
        // a press anywhere in the window outside the rows ends the edit, as Enter does, and takes the mark away
        // (see Root_PointerPressed);
        // presses inside popups (the list of the choice editor) never reach the window content
        private void DataTable_Loaded(object sender, RoutedEventArgs e)
        {
            // the alignment of the numbers is a setting, changed on its own tab while this one is away
            SettingsService.Instance.NumberAlignmentChanged -= ShowAgain;
            SettingsService.Instance.NumberAlignmentChanged += ShowAgain;
            ShowAgain();

            if (_root != null || XamlRoot?.Content is not UIElement root) return;
            _root = root;

            // registered with handledEventsToo:
            // a button or a box marks the press on it handled, so the table would never see that press otherwise
            _root.AddHandler(PointerPressedEvent, new PointerEventHandler(Root_PointerPressed), handledEventsToo: true);
        }

        // the table left the window: a drag ends, and the setting and the window are let go
        private void DataTable_Unloaded(object sender, RoutedEventArgs e)
        {
            StopDrag();
            SettingsService.Instance.NumberAlignmentChanged -= ShowAgain;
            _root?.RemoveHandler(PointerPressedEvent, new PointerEventHandler(Root_PointerPressed));
            _root = null;
        }


        // === pointer ===

        // a press anywhere in the window:
        // beside the rows it takes the text of an open editor and takes the mark away, and keeps the ticks
        // (only the select-all-box drops every tick at once)
        private void Root_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (!IsPrimaryPress(e)) return;
            for (DependencyObject? element = e.OriginalSource as DependencyObject; element != null; element = VisualTreeHelper.GetParent(element))
            {
                if (ReferenceEquals(element, Body)) return;
            }
            if (!_editing && !HasCurrent) return;
            CommitEdit(refocus: false); // the press gave the focus to what it hit
            ClearCurrent();
        }

        // --- workaround: a scroll viewer that only scrolls sideways keeps the wheel ---
        // problem: once the columns are wider than the table its scroll viewer takes the wheel, scrolls sideways and
        // never hands it on, so the page stops under the pointer; seen on the "How the Allocation Works" page at
        // the least window width, no public issue found
        // fix: a table that is only shown scrolls the page around it itself; Shift and a sideways wheel stay with the table
        private void Sheet_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
        {
            if (!_isStatic || HorizontalScroller.ScrollableWidth <= 0 || IsDown(VirtualKey.Shift)) return;
            Microsoft.UI.Input.PointerPointProperties wheel = e.GetCurrentPoint(this).Properties;
            if (wheel.IsHorizontalMouseWheel) return;
            _scroller ??= FindScroller();
            if (_scroller == null) return;
            _scroller.ChangeView(null, _scroller.VerticalOffset - wheel.MouseWheelDelta, null, disableAnimation: true);
            e.Handled = true;
        }

        // only the left button of a mouse marks and ticks; the middle and the right one leave the ticks as they are
        private bool IsPrimaryPress(PointerRoutedEventArgs e) =>
            e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || e.GetCurrentPoint(this).Properties.IsLeftButtonPressed;

        // the cell under a point of the rows
        // - column -1: the check column
        // - a row past the last one: no row
        private (int Row, int Column) HitTest(Point point)
        {
            int row = (int)Math.Floor(point.Y / RowHeight);
            if (point.X < CheckWidth) return (row, -1);
            double x = CheckWidth;
            for (int column = 0; column < _widths.Length; column++)
            {
                x += _widths[column];
                if (point.X < x) return (row, column);
            }
            return (row, _widths.Length - 1);
        }

        // a press on the rows, after the text of an open editor is taken:
        // - on the check column: ticks the row, as its check box does
        // - with Shift or Ctrl: ticks rows and marks no cell
        // - plain: marks the cell and keeps the ticks, until it becomes a drag
        // (a table that is only shown marks the cell, or takes the mark off it again)
        private void Body_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (_model == null || !IsPrimaryPress(e)) return;
            (int row, int column) = HitTest(e.GetCurrentPoint(Body).Position);
            if (row < 0 || row >= RowCount) return;

            bool wasEditing = _editing;
            CommitEdit();
            Focus(FocusState.Pointer);
            e.Handled = true;

            // the check column ticks the row, as its box does
            if (column < 0)
            {
                BoxClicked(RowAt(row), !RowAt(row).IsChecked);
                return;
            }

            bool shift = IsDown(VirtualKey.Shift);
            bool control = IsDown(VirtualKey.Control);
            _pressRow = row;
            _pressColumn = column;
            _selecting = Body.CapturePointer(e.Pointer);

            // a table that is only shown marks the cell, or takes the mark off it again, and ticks nothing
            if (_isStatic)
            {
                _clickClears = HasCurrent && _row == row && _column == column;
                MoveTo(row, column);
                _rowDrag = false;
                return;
            }

            // Shift ticks from the anchor row to this one, instead of the ticks (with Ctrl on top of them); Ctrl turns
            // this row over and makes it the anchor; neither marks a cell
            if (shift || control)
            {
                ClearCurrent();
                if (shift && !control) ClearTicks();
                int from = shift ? AnchorIndex(row) : row;
                if (!shift) _rowAnchor = RowAt(row);
                BeginRowDrag(from, inverts: control && !shift);
                TickRows(row);
                return;
            }

            // a plain press marks the cell and keeps the ticks; it becomes a drag over rows once it leaves the cell,
            // which drops them and ticks the rows it passes
            _rowAnchor = RowAt(row);
            _clickClears = !wasEditing && HasCurrent && Range.IsSingleCell && _row == row && _column == column;
            MoveTo(row, column);
            BeginRowDrag(row, inverts: false);
            _rowDrag = false;
            _freshDrag = true;
        }

        // the check box of a row was clicked:
        // ticks or clears that row alone and makes it the anchor row;
        // with Shift it ticks from the anchor row to that row, as a click on a cell does
        public void BoxClicked(TableRow row, bool value)
        {
            if (_model == null) return;
            int index = IndexOf(row);
            if (IsDown(VirtualKey.Shift) && index >= 0)
            {
                ClearCurrent();
                if (!IsDown(VirtualKey.Control)) ClearTicks();
                BeginRowDrag(AnchorIndex(index), inverts: false);
                TickRows(index);
                return;
            }
            ClearCurrent();
            row.IsChecked = value;
            _rowAnchor = row;
        }

        // starts a block of ticked rows that reaches from a row, on top of the ticks there are;
        // inverts: the rows of the block change their tick
        private void BeginRowDrag(int from, bool inverts)
        {
            _rowDrag = true;
            _freshDrag = false;
            _dragFrom = from;
            _dragTop = _dragBottom = -1;
            _dragInverts = inverts;
            _dragBefore = _model == null ? [] : [.. _model.Rows.Where(row => row.IsChecked)];
        }

        // ticks the block from the row the drag reaches from to this one, on top of the ticks before it or turning
        // them over
        // (only the rows the block covers now or covered before are looked at, and the counts follow once)
        private void TickRows(int to)
        {
            if (_model == null || _dragFrom < 0) return;
            int top = Math.Min(_dragFrom, to);
            int bottom = Math.Max(_dragFrom, to);
            List<(TableRow, bool)> ticks = [];
            foreach (int index in Covered(_dragTop, _dragBottom).Union(Covered(top, bottom)))
            {
                if (index >= RowCount) continue;
                TableRow row = RowAt(index);
                bool inBlock = index >= top && index <= bottom;
                bool before = _dragBefore.Contains(row);
                bool ticked = _dragInverts ? before != inBlock : before || inBlock;
                if (row.IsChecked != ticked) ticks.Add((row, ticked));
            }
            _dragTop = top;
            _dragBottom = bottom;
            if (ticks.Count > 0) _model.SetChecked(ticks);
        }

        // clears the tick of every row of the model, shown or not; the counts follow once
        private void ClearTicks()
        {
            if (_model == null) return;
            List<(TableRow, bool)> ticks = [.. _model.Rows.Where(row => row.IsChecked).Select(row => (row, false))];
            if (ticks.Count > 0) _model.SetChecked(ticks);
        }

        // the place of the anchor row in this table; a row that is not here becomes the anchor itself
        private int AnchorIndex(int row)
        {
            int index = _rowAnchor == null ? -1 : IndexOf(_rowAnchor);
            if (index >= 0) return index;
            _rowAnchor = RowAt(row);
            return row;
        }

        private int IndexOf(TableRow row) => _group != null ? _group.Rows.IndexOf(row) : _model?.VisibleRows.IndexOf(row) ?? -1;

        // the pointer moved while it is down on the rows:
        // the block of ticked rows follows it; past the edge of the scroll area the rows scroll on under it
        private void Body_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!_selecting || _model == null || _isStatic) return;
            _scroller ??= FindScroller();
            if (_scroller != null)
            {
                _dragPoint = e.GetCurrentPoint(_scroller).Position;
                if (PastEdge() != 0) StartAutoScroll();
            }
            DragTo(e.GetCurrentPoint(Body).Position);
        }

        // the pointer was let go on the rows:
        // whatever ticked rows leaves no cell marked;
        // a plain click keeps its cell marked, or takes the mark off it again
        private void Body_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            ReleaseRows(e.GetCurrentPoint(Body).Position);
            if (!_selecting) return;
            bool clear = _rowDrag || _clickClears;
            StopDrag();
            Body.ReleasePointerCapture(e.Pointer);
            if (clear) ClearCurrent();
        }

        // a lost pointer capture: the drag ends where it is
        private void Body_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
        {
            StopDrag();
            ReleaseRows(e.GetCurrentPoint(Body).Position);
        }

        // takes the drag to a point of the rows:
        // a plain press becomes a drag once the pointer leaves its cell; the mark goes, and so do the ticks,
        // and the rows passed over are ticked
        private void DragTo(Point point)
        {
            if (RowCount == 0) return;
            (int row, int column) = HitTest(point);
            row = Math.Clamp(row, 0, RowCount - 1);
            column = Math.Max(0, column);
            if (!_rowDrag)
            {
                if (row == _pressRow && column == _pressColumn) return;
                _rowDrag = true;
                ClearCurrent();
                if (_freshDrag)
                {
                    ClearTicks();
                    _dragBefore = [];
                }
            }
            TickRows(row);
        }

        private void StopDrag()
        {
            _selecting = false;
            _clickClears = false;
            _autoScroll?.Stop();
        }

        // the scroll area around the rows: the nearest ScrollViewer above them that scrolls up and down
        private ScrollViewer? FindScroller()
        {
            for (DependencyObject? element = VisualTreeHelper.GetParent(Body); element != null; element = VisualTreeHelper.GetParent(element))
            {
                if (element is ScrollViewer { VerticalScrollMode: not ScrollMode.Disabled } scroller) return scroller;
            }
            return null;
        }

        // how far the pointer is above (negative) or below (positive) the scroll area, 0 inside it
        private double PastEdge()
        {
            if (_scroller == null) return 0;
            if (_dragPoint.Y < 0) return _dragPoint.Y;
            return Math.Max(0, _dragPoint.Y - _scroller.ViewportHeight);
        }

        private void StartAutoScroll()
        {
            if (_autoScroll == null)
            {
                _autoScroll = DispatcherQueue.CreateTimer();
                _autoScroll.Interval = AutoScrollInterval;
                _autoScroll.Tick += AutoScroll_Tick;
            }
            if (!_autoScroll.IsRunning) _autoScroll.Start();
        }

        // the block takes the row now under the pointer, then the rows scroll on by a step
        private void AutoScroll_Tick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
        {
            double past = PastEdge();
            if (!_selecting || _scroller == null || past == 0)
            {
                sender.Stop();
                return;
            }
            DragTo(_scroller.TransformToVisual(Body).TransformPoint(_dragPoint));
            double step = Math.Clamp(Math.Abs(past) * AutoScrollFactor, AutoScrollMin, AutoScrollMax) * Math.Sign(past);
            _scroller.ChangeView(null, _scroller.VerticalOffset + step, null, disableAnimation: true);
        }

        // tells every built row the press is over and which cell is under the pointer;
        // the cells missed every enter and exit while the pointer was captured, so only the cell under it hovers
        private void ReleaseRows(Point point)
        {
            (int row, int column) = HitTest(point);
            bool inside = point.X >= 0 && point.X < Body.ActualWidth && row >= 0 && row < RowCount;
            TableRow? hovered = inside ? RowAt(row) : null;
            foreach (DataTableRow shown in _shownRows) shown.Release(shown.Shows(hovered) ? column : -1);
        }

        // a double click on a cell: opens its editor
        private void Body_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (_model == null || _isStatic) return;
            (int row, int column) = HitTest(e.GetPosition(Body));
            if (row < 0 || row >= RowCount || column < 0) return;
            // the second click of a double click may have taken the mark away, or would on its release
            _clickClears = false;
            _rowDrag = false;
            MoveTo(row, column);
            BeginEdit(null);
            e.Handled = true;
        }

        // select-all-box:
        // a click takes some ticked rows to none, none to all, all to none
        private void AllCheck_Click(object sender, RoutedEventArgs e)
        {
            if (_model == null) return;
            if (_group == null)
            {
                _model.CheckAll(_model.AllChecked == false);
                return;
            }
            bool value = !_group.Rows.Any(row => row.IsChecked);
            foreach (TableRow row in _group.Rows) row.IsChecked = value;
            UpdateAllCheck();
        }


        // === keyboard ===

        // a key on the table while no editor is open:
        // - up, down, left, right, Page Up, Page Down, Home, End: move the current cell; with Shift the block grows
        //   (Ctrl+up, down, left, right: to the first or last row or column)
        // - Tab and Enter: move on, with Shift back
        // - F2: opens the editor
        // - Escape: the block shrinks to the current cell
        // - Delete and Backspace: clear the block
        // - Space: ticks or clears the rows of the block
        // - Ctrl+A, Ctrl+C, Ctrl+X, Ctrl+V: every cell, copy, cut, paste
        protected override void OnKeyDown(KeyRoutedEventArgs e)
        {
            base.OnKeyDown(e);
            if (_editing || _model == null || e.Handled) return;

            bool shift = IsDown(VirtualKey.Shift);
            bool control = IsDown(VirtualKey.Control);
            int lastRow = RowCount - 1;
            int lastColumn = _model.VisibleColumns.Count - 1;
            if (lastRow < 0 || lastColumn < 0) return;

            // a table that is only shown moves the mark it has and copies it, and leaves every other key to the page
            if (_isStatic && (!HasCurrent || shift || e.Key is not (VirtualKey.Up or VirtualKey.Down or VirtualKey.Left or VirtualKey.Right or VirtualKey.Home or VirtualKey.End or VirtualKey.Escape or VirtualKey.C)))
            {
                return;
            }

            // the first key a table gets without a current cell starts at the top left
            if (!HasCurrent && e.Key is VirtualKey.Up or VirtualKey.Down or VirtualKey.Left or VirtualKey.Right or VirtualKey.Tab or VirtualKey.Enter or VirtualKey.F2)
            {
                MoveTo(0, 0);
                e.Handled = true;
                return;
            }

            int page = PageRows;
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
                case VirtualKey.Delete or VirtualKey.Back when HasCurrent: _model.Clear(Shifted(Range)); break;
                case VirtualKey.Space when HasCurrent: ToggleChecks(); break;
                case VirtualKey.A when control: SelectBlock(0, 0, lastRow, lastColumn); break;
                case VirtualKey.C when control && HasCurrent: Copy(); break;
                case VirtualKey.X when control && HasCurrent: Copy(); _model.Clear(Shifted(Range)); break;
                case VirtualKey.V when control: Paste(); break;
                default: e.Handled = false; break;
            }
        }

        // a character typed on the current cell:
        // opens its editor with that character in place of the text of the cell, the way a spreadsheet does
        private void DataTable_CharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs args)
        {
            if (_editing || _isStatic || !HasCurrent || !CanEdit(_model!.VisibleColumns[_column]) || char.IsControl(args.Character) || args.Character == ' ' || IsDown(VirtualKey.Control)) return;
            BeginEdit(args.Character.ToString());
            args.Handled = true;
        }

        // Tab walks the cells to the right and on into the next row; Shift+Tab walks back
        private void MoveByTab(bool backwards)
        {
            if (_model == null) return;
            int columns = _model.VisibleColumns.Count;
            int place = Math.Clamp(_row * columns + _column + (backwards ? -1 : 1), 0, RowCount * columns - 1);
            MoveTo(place / columns, place % columns);
        }

        // Space: the rows of the block take the tick the row of the current cell does not have
        private void ToggleChecks()
        {
            if (_model == null) return;
            TableRange range = Range;
            bool value = !RowAt(_row).IsChecked;
            for (int row = range.Top; row <= range.Bottom; row++) RowAt(row).IsChecked = value;
        }

        private static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);


        // === current cell and block ===

        // moves the current cell; extend keeps the other corner, so the block between them is selected
        private void MoveTo(int row, int column, bool extend = false)
        {
            if (_model == null || RowCount == 0 || _model.VisibleColumns.Count == 0) return;
            _row = Math.Clamp(row, 0, RowCount - 1);
            _column = Math.Clamp(column, 0, _model.VisibleColumns.Count - 1);
            if (!extend || _anchorRow < 0)
            {
                _anchorRow = _row;
                _anchorColumn = _column;
            }
            TickBlock(extend);
            UpdateOverlay();
            ScrollIntoView(_row, _column);
        }

        // a block of cells shows as its rows ticked, on top of the rows ticked before it began; a single cell ticks
        // nothing, and moving on without extending keeps the ticks as they are
        // (only the rows the block covers now or covered before are looked at, and the counts follow once)
        private void TickBlock(bool extend)
        {
            if (!extend || _model == null)
            {
                _ticksBefore = null;
                _blockTop = _blockBottom = -1;
                return;
            }
            if (_ticksBefore == null)
            {
                _ticksBefore = [.. Enumerable.Range(0, RowCount).Select(RowAt).Where(row => row.IsChecked)];
                _blockTop = _blockBottom = -1;
            }
            TableRange range = Range;
            int top = range.IsSingleCell ? -1 : range.Top;
            int bottom = range.IsSingleCell ? -1 : range.Bottom;
            List<(TableRow, bool)> ticks = [];
            foreach (int index in Covered(_blockTop, _blockBottom).Union(Covered(top, bottom)))
            {
                if (index >= RowCount) continue;
                TableRow row = RowAt(index);
                bool ticked = _ticksBefore.Contains(row) || (index >= top && index <= bottom && top >= 0);
                if (row.IsChecked != ticked) ticks.Add((row, ticked));
            }
            _blockTop = top;
            _blockBottom = bottom;
            if (ticks.Count > 0) _model.SetChecked(ticks);
        }

        // the rows from top to bottom; none for a top of -1
        private static IEnumerable<int> Covered(int top, int bottom) => top < 0 ? [] : Enumerable.Range(top, bottom - top + 1);

        private void SelectBlock(int anchorRow, int anchorColumn, int row, int column)
        {
            MoveTo(anchorRow, anchorColumn);
            MoveTo(row, column, extend: true);
        }

        // takes away the current cell and the block
        public void ClearCurrent()
        {
            CommitEdit();
            _row = _column = _anchorRow = _anchorColumn = -1;
            _ticksBefore = null;
            _blockTop = _blockBottom = -1;
            UpdateOverlay();
        }

        // puts the current cell on a place in the visible rows of the model and the focus into the table, for the
        // page that walks the problems
        public void Select(int row, int column)
        {
            CommitEdit();
            MoveTo(row - Base, column);
            Focus(FocusState.Programmatic);
        }

        // starts typing into a cell of a row, for a row just added
        public void EditCell(TableRow row, int column)
        {
            int index = _group != null ? _group.Rows.IndexOf(row) : _model?.VisibleRows.IndexOf(row) ?? -1;
            if (index < 0) return;
            MoveTo(index, column);
            BeginEdit(null);
        }

        // shows the current cell in its fill on the built rows; no cell is marked while an editor is open over it
        private void UpdateOverlay()
        {
            TableRow? marked = HasCurrent && !_editing ? RowAt(_row) : null;
            foreach (DataTableRow shown in _shownRows) shown.Mark(shown.Shows(marked) ? _column : -1);
        }

        // the page scrolls the rows, so the cell asks every scroll area around it to bring it into view
        private void ScrollIntoView(int row, int column)
        {
            Body.StartBringIntoView(new BringIntoViewOptions
            {
                AnimationDesired = false,
                TargetRect = new Rect(ColumnLeft(column), row * RowHeight, ColumnWidth(column), RowHeight)
            });
        }

        // the rows Page Up and Page Down move by: what the window shows of the table, give or take
        private int PageRows => Math.Max(1, (int)((XamlRoot?.Size.Height ?? 400) / RowHeight) - 4);


        // === editing ===

        // puts an editor at a place over the rows
        private static void Place(FrameworkElement element, double left, double top, double width, double height)
        {
            Canvas.SetLeft(element, left);
            Canvas.SetTop(element, top);
            element.Width = Math.Max(0, width);
            element.Height = Math.Max(0, height);
        }

        // --- workaround: blurred drop down of a combo box on a part pixel ---
        // problem: a cell can start between two device pixels (whole layout units at 150 percent, a scrolled table),
        // and the drop down of a combo box takes that offset over: its choices draw blurred and clipped by a pixel
        // fix: the editor is moved onto whole device pixels before it opens
        private void SnapToPixels(FrameworkElement editor)
        {
            if (XamlRoot?.Content is not UIElement root) return;
            double scale = XamlRoot.RasterizationScale;
            Point at = editor.TransformToVisual(root).TransformPoint(new Point(0, 0));
            double dx = Math.Round(at.X * scale) / scale - at.X;
            double dy = Math.Round(at.Y * scale) / scale - at.Y;
            if (Math.Abs(dx) < 0.001 && Math.Abs(dy) < 0.001) return;
            Canvas.SetLeft(editor, Canvas.GetLeft(editor) + dx);
            Canvas.SetTop(editor, Canvas.GetTop(editor) + dy);
            editor.UpdateLayout();
        }

        // opens the editor over the current cell:
        // the choice editor in a choice column, the number editor in a number column, the text editor in any other;
        // typed starts it with that text in place of the text of the cell
        private void BeginEdit(string? typed)
        {
            if (!HasCurrent || _model == null || !CanEdit(_model.VisibleColumns[_column])) return;
            CommitEdit();
            MoveTo(_row, _column);

            TableColumn column = _model.VisibleColumns[_column];
            _editedCell = CellAt(_row, _column);
            string text = typed ?? _editedCell.Text;
            Control editor = column.Kind switch
            {
                TableColumnKind.Choice => ChoiceEditor,
                TableColumnKind.Number => NumberEditor,
                _ => TextEditor
            };

            // 1 in from the sides, so the text of the editor stands where the text of the cell stood
            Place(editor, ColumnLeft(_column) + 1, _row * RowHeight + 2, ColumnWidth(_column) - 2, RowHeight - 4);
            AutomationProperties.SetName(editor, column.Header);
            _editing = true;
            editor.Visibility = Visibility.Visible;
            UpdateOverlay();
            editor.UpdateLayout(); // a control that was collapsed takes no focus before its first layout
            SnapToPixels(editor);

            if (editor == ChoiceEditor)
            {
                // a cell that names no option shows its text greyed until something is picked
                List<TableChoice> items = [new TableChoice(NoChoice), .. column.ChoicesFor?.Invoke(RowAt(_row)) ?? column.Choices.Select(choice => new TableChoice(choice))];
                ChoiceEditor.ItemsSource = items;
                ChoiceEditor.SelectedIndex = ChoiceIndex(items, typed, _editedCell.Text);
                ChoiceEditor.PlaceholderText = ChoiceEditor.SelectedIndex < 0 ? _editedCell.Text : string.Empty;
                // only its list shows: every close takes the pick, so the box itself is never needed;
                // drawn, it flashes over the cell with the text before the pick for a frame as the list closes
                ChoiceEditor.Opacity = 0;
                ChoiceEditor.Focus(FocusState.Programmatic);
                ChoiceEditor.IsDropDownOpen = true;
                return;
            }

            if (editor == NumberEditor) NumberEditor.Text = text;
            TextBox box = editor == TextEditor ? TextEditor : FindTextBox(NumberEditor) ?? TextEditor;
            box.Padding = EditorPadding;
            if (editor == NumberEditor) HideDeleteButton(box);
            box.Text = text;
            box.Focus(FocusState.Programmatic);
            if (typed != null) box.Select(text.Length, 0);
            else box.SelectAll();
        }

        // a typed column of an editable table, or a column edited in a table otherwise only looked at
        private bool CanEdit(TableColumn column) => _model != null && !column.IsReadOnly && (!_model.IsReadOnly || column.IsEditable);

        // the choice the list starts on, the first that holds:
        // 1. the first choice that can be picked and begins with the typed letter
        // 2. "(none)" for an empty cell
        // 3. the choice the cell names
        // -1 for a text that names no choice
        private static int ChoiceIndex(List<TableChoice> items, string? typed, string current)
        {
            if (typed != null)
            {
                int match = items.FindIndex(1, item => item.IsEnabled && item.Text.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase));
                if (match > 0) return match;
            }
            if (current.Trim().Length == 0) return 0;
            return items.FindIndex(1, item => string.Equals(item.Text, current.Trim(), StringComparison.CurrentCultureIgnoreCase));
        }

        // closes the open editor and takes what it holds as the text of its cell;
        // a choice editor with nothing picked keeps the text of the cell
        // (refocus false leaves the focus where it is)
        private void CommitEdit(bool refocus = true)
        {
            if (!_editing) return;
            string? text = ChoiceEditor.Visibility == Visibility.Visible
                ? ChoiceEditor.SelectedItem is TableChoice chosen ? (chosen.Text == NoChoice ? string.Empty : chosen.Text) : null
                : NumberEditor.Visibility == Visibility.Visible
                    ? (FindTextBox(NumberEditor)?.Text ?? NumberEditor.Text)
                    : TextEditor.Text;
            EndEdit(refocus);
            if (_editedCell != null && text != null) _editedCell.Text = text;
            _editedCell = null;
        }

        // closes the open editor and keeps the text of its cell
        private void CancelEdit()
        {
            if (!_editing) return;
            EndEdit();
            _editedCell = null;
        }

        // hides every editor and shows the current cell again; the focus goes back to the table unless refocus is false
        private void EndEdit(bool refocus = true)
        {
            _editing = false;
            ChoiceEditor.IsDropDownOpen = false;
            TextEditor.Visibility = Visibility.Collapsed;
            ChoiceEditor.Visibility = Visibility.Collapsed;
            NumberEditor.Visibility = Visibility.Collapsed;
            if (refocus) Focus(FocusState.Programmatic);
            UpdateOverlay();
        }

        // a key in an editor:
        // - Enter: takes its text and moves to the row below, with Shift above
        // - Tab: takes its text and moves to the next cell, with Shift the one before
        // - Escape: keeps the text of the cell
        // (an open list of the choice editor takes its own keys; it commits when it closes)
        private void Editor_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (ReferenceEquals(sender, ChoiceEditor) && ChoiceEditor.IsDropDownOpen) return;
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
                case VirtualKey.Escape:
                    CancelEdit();
                    e.Handled = true;
                    break;
            }
        }

        // the focus left an editor:
        // for somewhere else, what was typed is taken; its own list and its own buttons are not somewhere else
        private void Editor_LostFocus(object sender, RoutedEventArgs e)
        {
            if (!_editing || ChoiceEditor.IsDropDownOpen) return;
            if (FocusManager.GetFocusedElement(XamlRoot) is DependencyObject focused && IsWithin(focused, (DependencyObject)sender)) return;
            CommitEdit();
        }

        // choice editor, its list closed:
        // a pick, a click outside or Esc closes the list; what is picked then is taken
        private void ChoiceEditor_DropDownClosed(object? sender, object e)
        {
            if (_editing) CommitEdit();
        }

        // choice editor, a pick in its open list:
        // the pick is taken at once, so the box does not stay over the cell for as long as the list takes to close,
        // the text before the pick and the one after it crossing (a quarter second, seen in a frame run);
        //
        // the box changes its selection only when a pick is committed, by a click or Enter,
        // never while the up and down keys walk the list
        private void ChoiceEditor_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_editing && ChoiceEditor.IsDropDownOpen) CommitEdit();
        }

        private static bool IsWithin(DependencyObject element, DependencyObject parent)
        {
            for (DependencyObject? current = element; current != null; current = VisualTreeHelper.GetParent(current))
            {
                if (ReferenceEquals(current, parent)) return true;
            }
            return false;
        }

        // --- workaround: NumberBox has no way to drop the clear button of its text box ---
        // problem: the delete button of the inner TextBox is shown by its visual states, which override a Visibility
        // set from code, and it takes the room of the number in a narrow cell (checked in a run)
        // fix: cap its width at 0 (Width, MinWidth and MaxWidth; the states only touch Visibility), once its template
        // exists, which for a box just shown is after its first layout
        private void HideDeleteButton(TextBox box)
        {
            box.ApplyTemplate();
            if (FindNamed(box, "DeleteButton") is not Button delete)
            {
                // the template of a box just shown is built with its first layout
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (FindNamed(box, "DeleteButton") is Button later) Shrink(later);
                });
                return;
            }
            Shrink(delete);

            static void Shrink(Button delete)
            {
                delete.Width = 0;
                delete.MinWidth = 0;
                delete.MaxWidth = 0;
                delete.Margin = new Thickness(0);
                delete.Padding = new Thickness(0);
                delete.IsTabStop = false;
            }
        }

        // the first element of that name under parent; null without one
        private static DependencyObject? FindNamed(DependencyObject parent, string name)
        {
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, index);
                if (child is FrameworkElement { Name: var found } && found == name) return child;
                if (FindNamed(child, name) is DependencyObject inner) return inner;
            }
            return null;
        }

        // the first TextBox under parent; null without one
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


        // === clipboard ===

        // copies the block as text, see TableModel.Copy
        private void Copy()
        {
            if (_model == null) return;
            var package = new DataPackage();
            package.SetText(_model.Copy(Shifted(Range)));
            Clipboard.SetContent(package);
        }

        // pastes from the current cell, or from the top left without one, and selects what was written
        private async void Paste()
        {
            if (_model == null) return;
            DataPackageView content = Clipboard.GetContent();
            if (!content.Contains(StandardDataFormats.Text)) return;
            string text = await content.GetTextAsync();

            // a group pastes into its own rows only; the rows below it belong to the next group
            int? lastRow = _group != null ? Base + RowCount - 1 : null;
            TableRange written = _model.Paste(Base + Math.Max(0, _row), Math.Max(0, _column), text, lastRow);
            SelectBlock(written.Bottom - Base, written.Right, written.Top - Base, written.Left);
        }


        // === sorting ===

        // sort-button:
        // a click sorts by its column: ascending, then descending, then not at all
        public void SortFromHeader(TableColumn column)
        {
            CommitEdit();
            _model?.CycleSort(column);
        }

        // the column the rows are sorted by and its direction, for RestoreSort; no column while they are not sorted
        public (TableColumn? Column, TableSortDirection Direction) SortState()
        {
            TableColumn? sorted = _model?.Columns.FirstOrDefault(column => column.SortDirection != TableSortDirection.None);
            return (sorted, sorted?.SortDirection ?? TableSortDirection.None);
        }

        // puts the sort back as SortState gave it; no sort where it gave no column
        // (a double click on a column title sorts twice before it renames)
        public void RestoreSort((TableColumn? Column, TableSortDirection Direction) state)
        {
            if (_model == null) return;
            TableColumn? column = state.Column ?? _model.Columns.FirstOrDefault();
            if (column != null) _model.Sort(column, state.Column == null ? TableSortDirection.None : state.Direction);
        }


        // === renaming columns ===

        public bool CanRename(TableColumn column) => column.CanRename && _model?.Rename != null;

        // the reason the name cannot be taken, or null once the column has it
        public string? RenameColumn(TableColumn column, string name) => _model?.Rename?.Invoke(column, name);

        // rename box:
        // opens over the column title of a column, once that column title is loaded
        public void BeginRename(TableColumn column)
        {
            CommitEdit();
            if (HeaderCells.Children.OfType<DataTableColumnHeader>().FirstOrDefault(header => header.Column == column) is not { } found) return;
            if (found.IsLoaded) found.BeginRename();
            else DispatcherQueue.TryEnqueue(found.BeginRename);
        }

        // the focus back on the table after the rename box closed
        public void FocusTable() => Focus(FocusState.Programmatic);


        // === column menu ===

        // menu-button:
        // opens the menu of its column under it: sort, filter, hide, and rename and remove where the column has them
        //
        // constrained to the window, since a menu in a popup window of its own shows the busy cursor until the pointer
        // moves
        public MenuFlyout? ShowColumnMenu(TableColumn column, FrameworkElement button, FrameworkElement header)
        {
            if (_model == null) return null;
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
            bool rename = CanRename(column) && header is DataTableColumnHeader, remove = column.CanRemove && model.Remove != null;
            if (rename || remove) menu.Items.Add(new MenuFlyoutSeparator());
            if (rename) menu.Items.Add(Item("Rename", "\uE8AC", ((DataTableColumnHeader)header).BeginRename));
            if (remove) menu.Items.Add(Item("Remove column", "\uE74D", () => model.Remove?.Invoke(column)));
            menu.ShowAt(button, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight });
            return menu;
        }

        // column filter:
        // opens in a flyout under the column title; its OK sets the filter of the column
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

        // one line of the menu: its text, its glyph where it has one, and what a click does
        private static MenuFlyoutItem Item(string text, string? glyph, Action action, bool isEnabled = true)
        {
            var item = new MenuFlyoutItem { Text = text, IsEnabled = isEnabled };
            if (glyph != null) item.Icon = new FontIcon { Glyph = glyph };
            item.Click += (_, _) => action();
            return item;
        }
    }
}
