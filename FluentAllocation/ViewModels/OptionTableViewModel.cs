using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.Models;
using FluentAllocation.ViewModels.Table;

namespace FluentAllocation.ViewModels
{
    // the options table:
    // the editable options, checked on every edit; the two counts are worked out from the priorities of the
    // participant table
    public partial class OptionTableViewModel : ObservableObject
    {
        // === fields ===

        private const int IdColumn = 0;
        private const int NameColumn = 1;
        private const int CapacityColumn = 2;
        private const int FirstChoicesColumn = 3;
        private const int AllWishesColumn = 4;

        private IReadOnlyList<IReadOnlyList<string>> _priorities = [];
        private int _participants;


        public OptionTableViewModel()
        {
            Table = new TableModel("option", "options", NewRow);
            Table.SetColumns(new TableColumn[]
            {
                new TableColumn("Id", IdColumn, 0.6, isNumber: true, fitsContent: true),
                new TableColumn("Name", NameColumn, 2, startsGroup: true),
                new TableColumn("Capacity", CapacityColumn, 1, TableColumnKind.Number, isNumber: true),
                new TableColumn("First choices", FirstChoicesColumn, 1, isReadOnly: true, isNumber: true, startsGroup: true),
                new TableColumn("All wishes", AllWishesColumn, 1, isReadOnly: true, isNumber: true)
            });
            Table.Edited += () =>
            {
                Check();
                Edited?.Invoke();
            };
        }


        // === events ===

        // the user changed the rows, once per change; the project saves them
        public event Action? Edited;

        // the options a priority may name changed
        public event Action? OptionsChanged;


        // === state ===

        public TableModel Table { get; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasProblems))]
        public partial string ProblemSummary { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool HasErrors { get; set; }

        public bool HasProblems => ProblemSummary.Length > 0;

        // "20 seats for 46 participants"
        [ObservableProperty]
        public partial string SeatsText { get; set; } = string.Empty;

        // the options a priority may name, those with a whole Id
        public IReadOnlyList<(int Id, string Name)> Options { get; private set; } = [];


        // === loading ===

        // the rows of the project; keepView, after an undo, leaves the search, the sort and the filters as they are
        public void Load(Project? project, bool keepView = false)
        {
            IEnumerable<TableRow> rows = (project?.Data ?? ProjectData.Empty).Options.Select(option => new TableRow(new[]
            {
                new TableCell(option.Id), new TableCell(option.Name.Text, option.Name), new TableCell(option.Capacity),
                new TableCell(string.Empty), new TableCell(string.Empty)
            }));
            if (keepView) Table.ReplaceRows(rows);
            else Table.SetRows(rows);
            Check();
        }

        // the rows as the project keeps them, every cell as typed
        public IReadOnlyList<OptionEntry> Entries()
        {
            return Table.Rows.Select(row => new OptionEntry(row.Cells[IdColumn].Text, row.Cells[NameColumn].Value, row.Cells[CapacityColumn].Text)).ToList();
        }

        private static TableRow Row(string id, string name, string capacity) => new(new[] { id, name, capacity, string.Empty, string.Empty });

        // a new option gets the next free Id and nothing else
        private TableRow NewRow()
        {
            int next = Table.Rows
                .Select(row => int.TryParse(row.Cells[IdColumn].Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int id) ? id : 0)
                .DefaultIfEmpty(0)
                .Max() + 1;
            return Row(next.ToString(CultureInfo.CurrentCulture), string.Empty, string.Empty);
        }


        // === counting ===

        // the wishes of the participants, as the participant table has them now
        public void CountWishes(IEnumerable<IReadOnlyList<string>> priorities, int participants)
        {
            _priorities = priorities.ToList();
            UpdateCounts();
            UpdateSeats(participants);
        }

        private void UpdateCounts()
        {
            foreach (TableRow row in Table.Rows)
            {
                string id = row.Cells[IdColumn].Text.Trim();
                string name = row.Cells[NameColumn].Text.Trim();
                bool Names(string wish) => wish.Length > 0 && (string.Equals(wish, name, StringComparison.CurrentCultureIgnoreCase) || wish == id);

                row.Cells[FirstChoicesColumn].Text = _priorities.Count(list => list.Count > 0 && Names(list[0])).ToString(CultureInfo.CurrentCulture);
                row.Cells[AllWishesColumn].Text = _priorities.Sum(list => list.Count(Names)).ToString(CultureInfo.CurrentCulture);
            }
        }

        private void UpdateSeats(int participants)
        {
            _participants = participants;
            int seats = Table.Rows.Sum(row => int.TryParse(row.Cells[CapacityColumn].Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int capacity) && capacity > 0 ? capacity : 0);
            SeatsText = $"{Count(seats, "seat")} for {Count(participants, "participant")}";
        }


        // === checking ===

        public void Check()
        {
            int errors = 0;

            Dictionary<string, int> ids = Counts(IdColumn);
            Dictionary<string, int> names = Counts(NameColumn);

            foreach (TableRow row in Table.Rows)
            {
                foreach (int index in new[] { IdColumn, NameColumn, CapacityColumn })
                {
                    string? problem = Problem(row.Cells[index].Text.Trim(), index, ids, names);
                    row.Cells[index].Mark(problem == null ? CellSeverity.None : CellSeverity.Error, problem);
                    if (problem != null) errors++;
                }
            }

            HasErrors = errors > 0;
            ProblemSummary = errors == 0 ? string.Empty : $"{Count(errors, "error")}. Errors stop the allocation.";
            UpdateCounts();
            UpdateSeats(_participants);

            List<(int Id, string Name)> options = [];
            foreach (TableRow row in Table.Rows)
            {
                if (int.TryParse(row.Cells[IdColumn].Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int id)) options.Add((id, row.Cells[NameColumn].Text.Trim()));
            }
            if (!options.SequenceEqual(Options))
            {
                Options = options;
                OptionsChanged?.Invoke();
            }
        }

        private static string? Problem(string text, int index, Dictionary<string, int> ids, Dictionary<string, int> names)
        {
            switch (index)
            {
                case IdColumn:
                    if (text.Length == 0) return "The Id is empty.";
                    if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out _)) return $"\"{text}\" is not a whole number.";
                    if (ids[text] > 1) return $"Id {text} is used {ids[text]} times.";
                    return null;
                case NameColumn:
                    if (text.Length == 0) return "The name is empty.";
                    if (names[text] > 1) return $"\"{text}\" is used {names[text]} times.";
                    return null;
                default:
                    if (text.Length == 0) return "The capacity is empty.";
                    if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int capacity)) return $"\"{text}\" is not a whole number.";
                    if (capacity < 0) return "The capacity is below 0.";
                    return null;
            }
        }

        private Dictionary<string, int> Counts(int column)
        {
            return Table.Rows
                .Select(row => row.Cells[column].Text.Trim())
                .Where(text => text.Length > 0)
                .GroupBy(text => text, StringComparer.CurrentCultureIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.CurrentCultureIgnoreCase);
        }


        // === private helpers ===

        private static string Count(int count, string one) => count == 1 ? $"1 {one}" : $"{count} {one}s";
    }
}
