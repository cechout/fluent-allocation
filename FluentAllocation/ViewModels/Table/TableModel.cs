using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.Persistence.Models;

namespace FluentAllocation.ViewModels.Table
{
    // the model of a data table:
    // its rows and columns, and what the user does with them apart from typing
    // - sort, filter, search and group
    // - tick rows
    // - copy, paste, add and remove
    //
    // no WinUI type, so the tests cover all of it
    //
    // places on screen are indexes into VisibleRows and VisibleColumns;
    // a cell is found through the CellIndex of its column
    public sealed partial class TableModel : ObservableObject
    {
        // === fields ===

        private readonly string _one; // what one row is called, e.g. "participant"
        private readonly string _many; // what several rows are called, e.g. "participants"
        private readonly Func<TableRow> _newRow; // makes the row AddRow adds
        private List<TableColumn> _visibleColumns = [];
        private TableColumn? _groupColumn;
        private HashSet<int> _readOnlyCells = []; // the cell indexes of the worked out columns, whose text is no edit
        private int _batch; // the depth of the changes in progress; Edited waits for the outermost to end
        private bool _edited; // something changed inside the batch
        private int _checking; // the depth of the tick changes in progress; the counts wait for the outermost to end
        private bool _loading; // rows set from the data are no edit
        private bool _applyingView; // a saved view put back is no change of the view
        private readonly HashSet<string> _collapsed = new(StringComparer.CurrentCultureIgnoreCase); // groups closed, by title


        // === constructor ===

        public TableModel(string one, string many, Func<TableRow> newRow)
        {
            _one = one;
            _many = many;
            _newRow = newRow;
            Rows.CollectionChanged += Rows_CollectionChanged;
        }


        // === state ===

        public ObservableCollection<TableColumn> Columns { get; } = [];
        public ObservableCollection<TableRow> Rows { get; } = []; // every row, in the order of the file
        public ObservableCollection<TableRow> VisibleRows { get; } = []; // the rows that pass the filters and the search, in the sort order

        public IReadOnlyList<TableColumn> VisibleColumns => _visibleColumns;

        // whether a group line stands before a shown column:
        // the column, or a hidden column between it and the shown column before it, starts a group;
        // so hiding the column a group line belonged to moves the group line on to the next shown column:
        // columns Id, Name | Priority 1, Priority 2 with Priority 1 hidden → Id, Name | Priority 2
        // (| is the group line; it never stands before the first shown column)
        public bool StartsShownGroup(TableColumn column)
        {
            int at = Columns.IndexOf(column);
            if (at < 0 || !Columns.Take(at).Any(before => before.IsVisible)) return false;
            for (int index = at; index >= 0; index--)
            {
                if (index < at && Columns[index].IsVisible) return false;
                if (Columns[index].StartsGroup) return true;
            }
            return false;
        }

        // a table to look at (a result): sorted, filtered, searched and copied, never typed into, pasted over or cleared
        public bool IsReadOnly { get; init; }

        // an edge between two columns is being dragged in one table, the widths in pixels; the other tables of the
        // model follow it, and the weights are set once it ends
        public event Action<object, IReadOnlyList<double>>? ColumnsDragged;

        public void DragColumns(object source, IReadOnlyList<double> widths) => ColumnsDragged?.Invoke(source, widths);

        public event Action? ColumnsChanged; // raised when the columns, or which of them show, changed

        // what renames or removes a column the user may rename, set by the owner of the table;
        // Rename answers with the reason a name cannot be taken, or null
        public Func<TableColumn, string, string?>? Rename { get; set; }

        public Action<TableColumn>? Remove { get; set; }

        public event Action? WidthsChanged; // raised once after the weights of the columns were set together

        // raised once after each change of the user to the rows: a typed cell, a paste, a clear, rows added or removed;
        // a paste of many cells is one change, and a load is none
        public event Action? Edited;

        // the column the rows are grouped by; null shows them as one block
        public TableColumn? GroupColumn
        {
            get => _groupColumn;
            set
            {
                if (_groupColumn == value) return;
                _groupColumn = value;
                OnPropertyChanged();
                Refresh();
                OnViewChanged();
            }
        }

        // the visible rows by the value of the group column, in its order; empty while nothing is grouped
        public IReadOnlyList<TableGroup> Groups { get; private set; } = [];

        public event Action? GroupsChanged; // raised after every refresh while the rows are grouped, and when grouping is switched off

        // the text of the search box; a row shows while one of its shown cells holds it
        [ObservableProperty]
        public partial string SearchText { get; set; } = string.Empty;

        partial void OnSearchTextChanged(string value) => Refresh();

        // the counts of the rows:
        // no filter and no search → "46 participants"
        // a filter on Department  → "8 of 46 participants shown, filtered by Department"
        [ObservableProperty]
        public partial string StatusText { get; private set; } = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasChecked))]
        public partial int CheckedCount { get; private set; }

        public bool HasChecked => CheckedCount > 0;

        public event Action? TicksChanged; // the ticked rows changed, once per change, also when their count stays the same

        [ObservableProperty]
        public partial bool IsEmpty { get; private set; } = true;

        public string CheckedText => CheckedCount > 0 ? $"{CheckedCount} selected" : string.Empty; // "2 selected"; empty while no row is ticked

        // select-all-box: ticked when every visible row is, empty when none is, null between
        public bool? AllChecked
        {
            get
            {
                int shown = VisibleRows.Count(row => row.IsChecked);
                return shown == 0 ? false : shown == VisibleRows.Count ? true : null;
            }
        }


        // === loading ===

        // sets the columns anew:
        // a column whose column title was there before keeps its sort, its share of the width, whether it shows and
        // the grouping;
        // without a sort the rows are sorted by the first column, the Id
        public void SetColumns(IEnumerable<TableColumn> columns)
        {
            TableColumn? sorted = Columns.FirstOrDefault(column => column.SortDirection != TableSortDirection.None);
            Dictionary<string, TableColumn> before = Columns.GroupBy(column => column.Header).ToDictionary(group => group.Key, group => group.First());
            string? groupHeader = _groupColumn?.Header;
            foreach (TableColumn column in Columns) column.PropertyChanged -= Column_PropertyChanged;
            Columns.Clear();
            foreach (TableColumn column in columns)
            {
                if (before.TryGetValue(column.Header, out TableColumn? old))
                {
                    column.Weight = old.Weight;
                    column.IsVisible = old.IsVisible;
                }
                column.PropertyChanged += Column_PropertyChanged;
                Columns.Add(column);
            }
            if (!Columns.Any(column => column.IsVisible) && Columns.Count > 0) Columns[0].IsVisible = true;
            TableColumn? keeps = sorted == null ? null : Columns.FirstOrDefault(column => column.Header == sorted.Header);
            if (keeps != null) keeps.SortDirection = sorted!.SortDirection;
            else if (sorted == null && Columns.Count > 0) Columns[0].SortDirection = TableSortDirection.Ascending;
            _visibleColumns = [.. Columns.Where(column => column.IsVisible)];
            foreach (TableRow row in Rows) Watch(row, false);
            _readOnlyCells = [.. Columns.Where(column => column.IsReadOnly).Select(column => column.CellIndex)];
            foreach (TableRow row in Rows) Watch(row, true);
            if (_groupColumn != null)
            {
                // the group column went with the columns before; a new column of the same column title takes over
                _groupColumn = Columns.FirstOrDefault(column => column.Header == groupHeader);
                OnPropertyChanged(nameof(GroupColumn));
                if (_groupColumn == null)
                {
                    Groups = [];
                    GroupsChanged?.Invoke();
                }
            }
            ColumnsChanged?.Invoke();
        }

        // gives a column a new column title; the groups show it again when the rows are grouped by that column
        public void RenameColumn(TableColumn column, string header)
        {
            column.Header = header;
            if (column != _groupColumn) return;
            OnPropertyChanged(nameof(GroupColumn));
            Refresh();
        }

        // the new shares of the columns, all at once, so no table lays out a mix of old and new ones
        public void SetWeights(IReadOnlyDictionary<TableColumn, double> weights)
        {
            foreach ((TableColumn column, double weight) in weights) column.Weight = weight;
            WidthsChanged?.Invoke();
            OnViewChanged();
        }


        // === view ===

        // raised when the user changed how the table looks: a width, a hidden column, the sort, the grouping, a group
        // opened or closed; not when a saved view is put back
        public event Action? ViewChanged;

        // a group closed by its title; the one block of a table not grouped has the title of its expander
        public bool IsCollapsed(string group) => _collapsed.Contains(group);

        public void SetCollapsed(string group, bool collapsed)
        {
            if (collapsed ? _collapsed.Add(group) : _collapsed.Remove(group)) OnViewChanged();
        }

        // the view as it is saved, by the column titles:
        // the widths, the hidden columns, the sort, the grouping and the closed groups
        public TableViewData CaptureView()
        {
            TableColumn? sorted = Columns.FirstOrDefault(column => column.SortDirection != TableSortDirection.None);
            return new TableViewData
            {
                Widths = Columns.GroupBy(column => column.Header).ToDictionary(group => group.Key, group => group.First().Weight),
                Hidden = [.. Columns.Where(column => !column.IsVisible).Select(column => column.Header)],
                SortColumn = sorted?.Header,
                SortDescending = sorted?.SortDirection == TableSortDirection.Descending,
                GroupColumn = _groupColumn?.Header,
                Collapsed = [.. _collapsed]
            };
        }

        // puts a saved view back on the columns of the same column titles;
        // a column the view does not know keeps its own width and shows;
        // withGroup false leaves the grouping to its owner (the result groups by a setting of the project)
        public void ApplyView(TableViewData view, bool withGroup = true)
        {
            _applyingView = true;
            foreach (TableColumn column in Columns)
            {
                if (view.Widths.TryGetValue(column.Header, out double weight) && weight > 0) column.Weight = weight;
                column.IsVisible = !view.Hidden.Contains(column.Header);
            }
            if (!Columns.Any(column => column.IsVisible) && Columns.Count > 0) Columns[0].IsVisible = true;
            foreach (TableColumn column in Columns)
            {
                column.SortDirection = column.Header != view.SortColumn ? TableSortDirection.None
                    : view.SortDescending ? TableSortDirection.Descending : TableSortDirection.Ascending;
            }
            _collapsed.Clear();
            _collapsed.UnionWith(view.Collapsed);
            if (withGroup) GroupColumn = Columns.FirstOrDefault(column => column.Header == view.GroupColumn);
            WidthsChanged?.Invoke();
            Refresh();
            _applyingView = false;
        }

        private void OnViewChanged()
        {
            if (!_applyingView) ViewChanged?.Invoke();
        }


        // === rows ===

        // sets the rows from the data and clears the search; the load is no edit
        public void SetRows(IEnumerable<TableRow> rows)
        {
            SearchText = string.Empty;
            Load(rows);
            Refresh();
        }

        // the rows again from the data, after an undo; the search, the sort, the filters and the current cell stay
        public void ReplaceRows(IEnumerable<TableRow> rows)
        {
            Load(rows);
            IsReplacing = true;
            try
            {
                Refresh();
            }
            finally
            {
                IsReplacing = false;
            }
            RowsReplaced?.Invoke();
        }

        // true while ReplaceRows shows the rows again, so a table keeps its current cell over the reset
        public bool IsReplacing { get; private set; }

        public event Action? RowsReplaced; // raised once ReplaceRows has shown every row again

        // takes the rows from the data, which is no edit
        private void Load(IEnumerable<TableRow> rows)
        {
            _loading = true;
            foreach (TableRow row in Rows) Watch(row, false); // a clear names no old rows
            Rows.Clear();
            foreach (TableRow row in rows) Rows.Add(row);
            _loading = false;
        }


        // === sort, filter and search ===

        // whether an edit can move a row: the rows are sorted or grouped, so the table refreshes after each edit
        public bool MovesRowsOnEdit => _groupColumn != null || Columns.Any(column => column.SortDirection != TableSortDirection.None);

        // shows the rows again from the rows of the file, in the order of the sort and the groups
        public void Refresh()
        {
            IEnumerable<TableRow> rows = Rows.Where(row => Passes(row, except: null));

            TableColumn? sorted = Columns.FirstOrDefault(column => column.SortDirection != TableSortDirection.None);
            if (sorted != null)
            {
                rows = sorted.SortDirection == TableSortDirection.Ascending
                    ? rows.OrderBy(row => row.Cells[sorted.CellIndex].Text, NaturalComparer.Instance)
                    : rows.OrderByDescending(row => row.Cells[sorted.CellIndex].Text, NaturalComparer.Instance);
            }

            // grouped, the rows of a group sit together, the groups in the order of their values, each sorted inside
            TableColumn? group = _groupColumn;
            if (group != null) rows = rows.OrderBy(row => Key(row.Cells[group.CellIndex].Text), NaturalComparer.Instance);

            VisibleRows.Clear();
            foreach (TableRow row in rows) VisibleRows.Add(row);
            UpdateGroups();
            UpdateStatus();
        }

        // builds the groups from the visible rows, in their order; no group while nothing is grouped
        private void UpdateGroups()
        {
            TableColumn? group = _groupColumn;
            if (group == null)
            {
                if (Groups.Count == 0) return;
                Groups = [];
                GroupsChanged?.Invoke();
                return;
            }

            List<TableGroup> groups = [];
            int start = 0;
            foreach (IGrouping<string, TableRow> rows in VisibleRows.GroupBy(row => Key(row.Cells[group.CellIndex].Text), StringComparer.CurrentCultureIgnoreCase))
            {
                List<TableRow> list = [.. rows];
                groups.Add(new TableGroup(rows.Key, start, list));
                start += list.Count;
            }
            Groups = groups;
            GroupsChanged?.Invoke();
        }

        // sorts the rows by one column, or by no column with TableSortDirection.None
        public void Sort(TableColumn column, TableSortDirection direction)
        {
            foreach (TableColumn other in Columns) other.SortDirection = other == column ? direction : TableSortDirection.None;
            Refresh();
            OnViewChanged();
        }

        // a click on a sort-button: ascending, then descending, then unsorted
        public void CycleSort(TableColumn column)
        {
            Sort(column, column.SortDirection switch
            {
                TableSortDirection.None => TableSortDirection.Ascending,
                TableSortDirection.Ascending => TableSortDirection.Descending,
                _ => TableSortDirection.None
            });
        }

        // the values of the rows the other filters and the search let through, with how often each is there
        public IReadOnlyList<TableFilterValue> FilterValues(TableColumn column)
        {
            return Rows
                .Where(row => Passes(row, except: column))
                .GroupBy(row => Key(row.Cells[column.CellIndex].Text), StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(group => group.Key, NaturalComparer.Instance)
                .Select(group => new TableFilterValue(group.Key, group.Count(), column.Filter?.Contains(group.Key) ?? true))
                .ToList();
        }

        // null, or every value selected, shows all rows again
        public void SetFilter(TableColumn column, IEnumerable<string>? values)
        {
            HashSet<string>? filter = values == null ? null : new HashSet<string>(values.Select(Key), StringComparer.CurrentCultureIgnoreCase);
            if (filter != null && FilterValues(column).All(value => filter.Contains(value.Value))) filter = null;
            column.SetFilter(filter);
            Refresh();
        }

        // whether a row shows: the filter of every column but except lets it through,
        // and one of its shown cells holds the search text
        private bool Passes(TableRow row, TableColumn? except)
        {
            foreach (TableColumn column in Columns)
            {
                if (column != except && column.Filter != null && !column.Filter.Contains(Key(row.Cells[column.CellIndex].Text))) return false;
            }

            string search = SearchText.Trim();
            return search.Length == 0
                || _visibleColumns.Any(column => row.Cells[column.CellIndex].Text.Contains(search, StringComparison.CurrentCultureIgnoreCase));
        }

        private static string Key(string text) => text.Trim(); // the text of a cell as the filters and the groups compare it


        // === ticked rows ===

        // ticks or clears every shown row; a hidden row keeps its tick
        public void CheckAll(bool value) => SetChecked(VisibleRows.Select(row => (row, value)));

        // ticks and clears rows in one go; the counts follow once, at the end
        public void SetChecked(IEnumerable<(TableRow Row, bool Value)> ticks)
        {
            _checking++;
            try
            {
                foreach ((TableRow row, bool value) in ticks) row.IsChecked = value;
            }
            finally
            {
                if (--_checking == 0) UpdateChecked();
            }
        }

        // removes the ticked rows, as one change
        public void RemoveChecked()
        {
            BeginChange();
            try
            {
                foreach (TableRow row in Rows.Where(row => row.IsChecked).ToList())
                {
                    Rows.Remove(row);
                    VisibleRows.Remove(row);
                }
                if (_groupColumn != null) UpdateGroups();
                UpdateStatus();
            }
            finally
            {
                EndChange();
            }
        }

        // a copy of each ticked row at the end, under the next free Id; the copies are ticked in place of the rows
        public void DuplicateChecked()
        {
            List<TableRow> originals = [.. Rows.Where(row => row.IsChecked)];
            if (originals.Count == 0) return;
            BeginChange();
            try
            {
                foreach (TableRow original in originals)
                {
                    TableRow copy = AddRow();
                    for (int index = 0; index < copy.Cells.Count && index < original.Cells.Count; index++)
                    {
                        if (copy.Cells[index].Text.Length == 0 && !_readOnlyCells.Contains(index))
                        {
                            copy.Cells[index].Text = original.Cells[index].Text;
                        }
                    }
                    original.IsChecked = false;
                    copy.IsChecked = true;
                }
            }
            finally
            {
                EndChange();
            }
        }


        // === editing more than one cell ===

        public TableCell CellAt(int row, int column) => VisibleRows[row].Cells[_visibleColumns[column].CellIndex]; // the cell at a place on screen

        // the cells of a block as text a spreadsheet takes, a tab between cells and a line break between rows:
        // "a", "b" over "c", "d" → "a\tb\r\nc\td"
        public string Copy(TableRange range)
        {
            return string.Join("\r\n", Enumerable.Range(range.Top, range.Bottom - range.Top + 1).Select(row =>
                string.Join("\t", Enumerable.Range(range.Left, range.Right - range.Left + 1).Select(column => CellAt(row, column).Text))));
        }

        // empties the cells of a block, as one change; a column that is worked out keeps its cells
        public void Clear(TableRange range)
        {
            if (IsReadOnly) return;
            BeginChange();
            try
            {
                for (int row = range.Top; row <= range.Bottom; row++)
                {
                    for (int column = range.Left; column <= range.Right; column++)
                    {
                        if (!_visibleColumns[column].IsReadOnly) CellAt(row, column).Text = string.Empty;
                    }
                }
            }
            finally
            {
                EndChange();
            }
        }

        // writes copied cells from the given cell on, as one change, and returns the block written
        // - lines past the last row: become new rows, or are left out past lastRow where one is given
        // - cells past the last column: are left out
        // - cells of a column that is worked out: keep their text
        public TableRange Paste(int row, int column, string text, int? lastRow = null)
        {
            List<string[]> lines = Lines(text);
            if (IsReadOnly || lines.Count == 0 || _visibleColumns.Count == 0) return new TableRange(row, column, row, column);

            int right = column;
            if (lastRow != null) lines = [.. lines.Take(Math.Max(1, lastRow.Value - row + 1))];
            BeginChange();
            try
            {
                for (int line = 0; line < lines.Count; line++)
                {
                    if (row + line >= VisibleRows.Count) AddRow();
                    for (int part = 0; part < lines[line].Length && column + part < _visibleColumns.Count; part++)
                    {
                        if (!_visibleColumns[column + part].IsReadOnly) CellAt(row + line, column + part).Text = lines[line][part];
                        right = Math.Max(right, column + part);
                    }
                }
            }
            finally
            {
                EndChange();
            }
            return new TableRange(row, column, row + lines.Count - 1, right);
        }

        // copied rows from a spreadsheet as new rows at the end, cell by cell from the first column
        public void AppendRows(string text)
        {
            if (Lines(text).Count == 0) return;
            Paste(VisibleRows.Count, 0, text);
        }

        // adds a new row at the end, shown whatever the sort and the filters say, so the user sees where it went;
        // grouped, it goes to the group of rows without a value
        public TableRow AddRow()
        {
            TableRow row = _newRow();
            BeginChange();
            try
            {
                Rows.Add(row);
                if (_groupColumn != null)
                {
                    Refresh();
                    if (!VisibleRows.Contains(row)) VisibleRows.Add(row);
                    return row;
                }
                VisibleRows.Add(row);
                UpdateStatus();
                return row;
            }
            finally
            {
                EndChange();
            }
        }

        // the lines of a copied text, each split into its cells; an empty last line is left out:
        // "a\tb\r\nc\r\n" → "a", "b" and "c"
        private static List<string[]> Lines(string text)
        {
            List<string> lines = [.. text.Replace("\r\n", "\n").Split('\n')];
            if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
            return [.. lines.Select(line => line.Split('\t'))];
        }


        // === problems ===

        // the next cell with an error or a warning after the given one, row by row, wrapping round; null when none
        public (int Row, int Column)? NextProblem(int row, int column, bool backwards)
        {
            int columns = _visibleColumns.Count;
            int cells = VisibleRows.Count * columns;
            if (cells == 0) return null;

            int start = Math.Clamp(row, 0, VisibleRows.Count - 1) * columns + Math.Clamp(column, 0, columns - 1);
            for (int step = 1; step <= cells; step++)
            {
                int place = ((start + (backwards ? -step : step)) % cells + cells) % cells;
                if (CellAt(place / columns, place % columns).Severity is CellSeverity.Warning or CellSeverity.Error) return (place / columns, place % columns);
            }
            return null;
        }


        // === private helpers ===

        // sets the counts of the rows and whether the table is empty
        private void UpdateStatus()
        {
            List<string> filters = [.. Columns.Where(column => column.IsFiltered).Select(column => column.Header)];
            if (SearchText.Trim().Length > 0) filters.Add("the search");

            IsEmpty = Rows.Count == 0;
            StatusText = filters.Count == 0
                ? Count(Rows.Count)
                : $"{VisibleRows.Count} of {Count(Rows.Count)} shown, filtered by {string.Join(", ", filters)}";
            UpdateChecked();
        }

        // counts the ticked rows and tells whoever shows them
        private void UpdateChecked()
        {
            CheckedCount = Rows.Count(row => row.IsChecked);
            OnPropertyChanged(nameof(CheckedText));
            OnPropertyChanged(nameof(AllChecked));
            TicksChanged?.Invoke();
        }

        private string Count(int count) => count == 1 ? $"1 {_one}" : $"{count} {_many}"; // 1 → "1 participant", 46 → "46 participants"

        // the rows changed:
        // the model watches the rows that came and lets go of the rows that left; a row added or removed is an edit
        private void Rows_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null) foreach (TableRow row in e.OldItems) Watch(row, false);
            if (e.NewItems != null) foreach (TableRow row in e.NewItems) Watch(row, true);
            if (e.Action == NotifyCollectionChangedAction.Reset) UpdateChecked();
            if (e.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove) MarkEdited();
        }

        // watches a row, or lets go of it: its tick, and the text of every cell the user can type into
        private void Watch(TableRow row, bool on)
        {
            row.PropertyChanged -= Row_PropertyChanged;
            if (on) row.PropertyChanged += Row_PropertyChanged;
            for (int index = 0; index < row.Cells.Count; index++)
            {
                row.Cells[index].PropertyChanged -= Cell_PropertyChanged;
                if (on && !_readOnlyCells.Contains(index)) row.Cells[index].PropertyChanged += Cell_PropertyChanged;
            }
        }

        // the text of a cell changed, which is an edit
        private void Cell_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TableCell.Text)) MarkEdited();
        }

        // --- one change of many edits ---
        // the edits between BeginChange and EndChange raise Edited once, as the outermost EndChange

        private void BeginChange() => _batch++;

        private void EndChange()
        {
            if (--_batch > 0 || !_edited) return;
            _edited = false;
            Edited?.Invoke();
        }

        private void MarkEdited()
        {
            if (_loading) return;
            if (_batch > 0) _edited = true;
            else Edited?.Invoke();
        }

        // the tick of a row changed: the counts follow, unless SetChecked is ticking several rows
        private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TableRow.IsChecked) && _checking == 0) UpdateChecked();
        }

        // a column was shown or hidden
        private void Column_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(TableColumn.IsVisible)) return;
            _visibleColumns = [.. Columns.Where(column => column.IsVisible)];
            ColumnsChanged?.Invoke();
            OnViewChanged();
        }

        // the order of a sort: numbers by their value and before texts, texts without case, empty cells after the rest:
        // "b", "10", "", "A", "2" → "2", "10", "A", "b", ""
        private sealed class NaturalComparer : IComparer<string>
        {
            public static readonly NaturalComparer Instance = new();

            public int Compare(string? x, string? y)
            {
                string a = (x ?? string.Empty).Trim(), b = (y ?? string.Empty).Trim();
                if (a.Length == 0 || b.Length == 0) return a.Length == b.Length ? 0 : a.Length == 0 ? 1 : -1;
                bool aNumber = decimal.TryParse(a, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal aValue);
                bool bNumber = decimal.TryParse(b, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal bValue);
                if (aNumber && bNumber) return aValue.CompareTo(bValue);
                if (aNumber != bNumber) return aNumber ? -1 : 1;
                return string.Compare(a, b, CultureInfo.CurrentCulture, CompareOptions.IgnoreCase);
            }
        }
    }
}
