using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.Models;
using FluentAllocation.ViewModels.Table;

namespace FluentAllocation.ViewModels
{
    // one row of the crowded list: the name of an option wished first by more participants than it holds,
    // and how far it is over, its first wishes against its seats
    public sealed record CrowdedOption(string Name, string Detail);

    // the options table:
    // the options to edit, checked on every edit
    // - the columns "First choices", "All wishes" and "Demand" are worked out from the priorities of the participants table
    // - the seats bar and the crowded list of the Lottery step are worked out here too
    // (Edited tells the project to save the rows)
    public partial class OptionTableViewModel : ObservableObject
    {
        // === fields ===

        // the cell of a row each column shows
        private const int IdColumn = 0;
        private const int NameColumn = 1;
        private const int CapacityColumn = 2;
        private const int FirstChoicesColumn = 3;
        private const int AllWishesColumn = 4;
        private const int DemandColumn = 5;

        private IReadOnlyList<IReadOnlyList<string>> _priorities = []; // the priorities of every participant, in rank order
        private int _participants; // how many participants there are
        private int _neededEach = 1; // the options every participant needs


        // === constructor ===

        public OptionTableViewModel()
        {
            Table = new TableModel("option", "options", NewRow);
            Table.SetColumns(new TableColumn[]
            {
                new TableColumn("Id", IdColumn, 0.6, isNumber: true, fitsContent: true),
                new TableColumn("Name", NameColumn, 2, startsGroup: true),
                new TableColumn("Capacity", CapacityColumn, 1, TableColumnKind.Number, isNumber: true),
                new TableColumn("First choices", FirstChoicesColumn, 1, isReadOnly: true, isNumber: true, startsGroup: true),
                new TableColumn("All wishes", AllWishesColumn, 1, isReadOnly: true, isNumber: true),
                new TableColumn("Demand", DemandColumn, 3, isReadOnly: true)
            });
            Table.Edited += () =>
            {
                Check();
                Edited?.Invoke();
            };
            Table.ColumnsChanged += () => OnPropertyChanged(nameof(ShowsDemand));
        }


        // === events ===

        public event Action? Edited; // the user changed the rows, once per change; the project saves them
        public event Action? OptionsChanged; // raised when the options a priority may name changed


        // === state ===

        public TableModel Table { get; }

        // the message of the problem bar; empty while no cell has a problem
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasProblems))]
        public partial string ProblemSummary { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool HasErrors { get; set; }

        public bool HasProblems => ProblemSummary.Length > 0;

        // the seats in the counts of the foot, "20 seats for 46 participants"
        [ObservableProperty]
        public partial string SeatsText { get; set; } = string.Empty;

        // the options a priority may name, those with a whole Id
        public IReadOnlyList<(int Id, string Name)> Options { get; private set; } = [];

        // the seats bar: the seats there are, filled by what the participants need;
        // what they need past the seats is a second bar, SeatOverflow
        [ObservableProperty]
        public partial IReadOnlyList<ChoicePart> SeatParts { get; set; } = [];

        [ObservableProperty]
        public partial IReadOnlyList<ChoicePart> SeatOverflow { get; set; } = [];

        // the value of the seats bar, the seats needed of the seats there are: "24 of 26 available seats"
        [ObservableProperty]
        public partial string SeatsNeededText { get; set; } = string.Empty;

        // the crowded list: the options wished first by more than they hold, the most crowded first;
        // CrowdedCountText says how many of all options they are, "2 of 8 options"
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasCrowded))]
        public partial IReadOnlyList<CrowdedOption> Crowded { get; set; } = [];

        [ObservableProperty]
        public partial string CrowdedCountText { get; set; } = string.Empty;

        public bool HasCrowded => Crowded.Count > 0;

        // "Wishes" in the top bar: whether the three columns worked out from the wishes of the participants show
        public bool ShowsDemand
        {
            get => DemandColumns.Any(column => column.IsVisible);
            set
            {
                if (value == ShowsDemand) return;
                foreach (TableColumn column in DemandColumns) column.IsVisible = value;
            }
        }

        private IEnumerable<TableColumn> DemandColumns => Table.Columns.Where(column => column.CellIndex is FirstChoicesColumn or AllWishesColumn or DemandColumn);


        // === loading ===

        // fills the table with the rows of the project;
        // keepView, after an undo, leaves the search, the sort and the filters as they are
        public void Load(Project? project, bool keepView = false)
        {
            IEnumerable<TableRow> rows = (project?.Data ?? ProjectData.Empty).Options.Select(option => new TableRow(new[]
            {
                new TableCell(option.Id), new TableCell(option.Name.Text, option.Name), new TableCell(option.Capacity),
                new TableCell(string.Empty), new TableCell(string.Empty), new BarCell(string.Empty, [])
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

        // a row with the Id, the name and the capacity given, its worked out cells empty
        private static TableRow Row(string id, string name, string capacity) => new(new TableCell[]
        {
            new(id), new(name), new(capacity), new(string.Empty), new(string.Empty), new BarCell(string.Empty, [])
        });

        // a new option gets the next free Id and nothing else:
        // 1, 2 and 7 taken → 8
        private TableRow NewRow()
        {
            int next = Table.Rows
                .Select(row => int.TryParse(row.Cells[IdColumn].Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int id) ? id : 0)
                .DefaultIfEmpty(0)
                .Max() + 1;
            return Row(next.ToString(CultureInfo.CurrentCulture), string.Empty, string.Empty);
        }


        // === counting ===

        // takes the wishes of the participants as the participants table has them at the moment, and counts again
        public void CountWishes(IEnumerable<IReadOnlyList<string>> priorities, int participants)
        {
            _priorities = priorities.ToList();
            UpdateCounts();
            UpdateSeats(participants);
        }

        // takes the options every participant needs, from the settings of the Lottery step
        public void SetNeededEach(int needed)
        {
            if (needed == _neededEach) return;
            _neededEach = needed;
            UpdateSeats(_participants);
        }

        // fills the three worked out cells of every option:
        // - "First choices": the participants who name the option first
        // - "All wishes": the participants who name it at any rank
        // - "Demand", a bar cell: the wishes per rank fill the capacity from the first rank on, the wishes past it are a second bar;
        //   both together are as long as the larger of wishes and capacity against the largest of the column
        //
        // capacity 3, wished first by 2 and second by 2 → in the bar 2 first and 1 second, past it 1 second, its text "4 / 3"
        // (a wish names an option by its name, whatever the case, or by its Id)
        private void UpdateCounts()
        {
            int ranks = _priorities.Select(list => list.Count).DefaultIfEmpty(0).Max();
            var demand = new List<(BarCell Cell, int[] Wishes, int Capacity)>();

            foreach (TableRow row in Table.Rows)
            {
                string id = row.Cells[IdColumn].Text.Trim();
                string name = row.Cells[NameColumn].Text.Trim();
                bool Names(string wish) => wish.Length > 0 && (string.Equals(wish, name, StringComparison.CurrentCultureIgnoreCase) || wish == id);

                int[] wishes = new int[ranks];
                foreach (IReadOnlyList<string> list in _priorities)
                {
                    for (int rank = 0; rank < list.Count; rank++) if (Names(list[rank])) wishes[rank]++;
                }

                row.Cells[FirstChoicesColumn].Text = (ranks > 0 ? wishes[0] : 0).ToString(CultureInfo.CurrentCulture);
                row.Cells[AllWishesColumn].Text = wishes.Sum().ToString(CultureInfo.CurrentCulture);
                if (row.Cells[DemandColumn] is BarCell bar) demand.Add((bar, wishes, CapacityOf(row)));
            }

            string Text((BarCell Cell, int[] Wishes, int Capacity) item) => $"{Number(item.Wishes.Sum())} / {Number(item.Capacity)}";
            int largest = demand.Select(item => Math.Max(item.Wishes.Sum(), item.Capacity)).DefaultIfEmpty(0).Max();
            string widest = demand.Select(Text).OrderByDescending(text => text.Length).FirstOrDefault() ?? string.Empty;

            foreach ((BarCell Cell, int[] Wishes, int Capacity) item in demand)
            {
                int total = item.Wishes.Sum();
                int whole = Math.Max(total, item.Capacity);
                List<ChoicePart> inside = [];
                List<ChoicePart> past = [];
                int room = item.Capacity;
                for (int rank = 0; rank < item.Wishes.Length; rank++)
                {
                    string label = $"{ResultViewModel.Ordinal(rank + 1)} choice";
                    int fits = Math.Min(item.Wishes[rank], room);
                    room -= fits;
                    inside.Add(new ChoicePart(label, fits, rank));
                    if (item.Wishes[rank] > fits) past.Add(new ChoicePart($"{label} past the capacity", item.Wishes[rank] - fits, rank));
                }
                inside.Add(new ChoicePart("Seats nobody wished for", room, ChoicePart.NotAllocated));

                item.Cell.WidestText = widest;
                item.Cell.Share = largest > 0 ? (double)whole / largest : 0;
                item.Cell.Overflow = past;
                item.Cell.Parts = inside;
                item.Cell.Text = Text(item);
            }
        }

        // works out the seats in the counts of the foot, the seats bar and the crowded list:
        // 24 needed, 26 seats → "Needed" 24, "To spare" 2
        // 30 needed, 26 seats → "Covered" 26, past them "Missing" 4
        private void UpdateSeats(int participants)
        {
            _participants = participants;
            int seats = Table.Rows.Sum(CapacityOf);
            SeatsText = $"{Count(seats, "seat")} for {Count(participants, "participant")}";

            int needed = participants * _neededEach;
            var crowded = Table.Rows
                .Select(row => (Name: row.Cells[NameColumn].Text.Trim(), First: int.TryParse(row.Cells[FirstChoicesColumn].Text, out int first) ? first : 0, Capacity: CapacityOf(row)))
                .Where(option => option.First > option.Capacity)
                .OrderByDescending(option => (double)option.First / Math.Max(1, option.Capacity))
                .ToList();

            // the seats are the whole, the need its fill:
            // all of it with seats to spare, or as far as the seats go and the rest past them
            SeatsNeededText = $"{Number(needed)} of {Number(seats)} available {(seats == 1 ? "seat" : "seats")}";
            if (needed <= seats)
            {
                SeatParts = [new ChoicePart("Needed", needed, ChoicePart.Covered), new ChoicePart("To spare", seats - needed, ChoicePart.NotAllocated)];
                SeatOverflow = [];
            }
            else
            {
                SeatParts = [new ChoicePart("Covered", seats, ChoicePart.Covered)];
                SeatOverflow = [new ChoicePart("Missing", needed - seats, ChoicePart.Missing)];
            }

            // the options wished first by more than they hold, the most crowded first, under a head that counts them
            CrowdedCountText = $"{Number(crowded.Count)} of {Count(Table.Rows.Count, "option")}";
            Crowded = [.. crowded.Select(option => new CrowdedOption(option.Name, $"{Count(option.First, "first wish", "first wishes")} for {Count(option.Capacity, "seat")}"))];
        }

        // the capacity of an option as a whole number; 0 while it is empty, no whole number or below 0
        private static int CapacityOf(TableRow row) => int.TryParse(row.Cells[CapacityColumn].Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int capacity) && capacity > 0 ? capacity : 0;


        // === checking ===

        // checks the Id, the name and the capacity of every option again after any edit, then counts the wishes and the seats;
        // tells with OptionsChanged when the options a priority may name changed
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

        // the problem of one cell, or null:
        // - the Id: empty, no whole number or used more than once
        // - the name: empty or used more than once, whatever the case
        // - the capacity: empty, no whole number or below 0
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

        // how often each text stands in a column, whatever the case; empty cells are left out
        private Dictionary<string, int> Counts(int column)
        {
            return Table.Rows
                .Select(row => row.Cells[column].Text.Trim())
                .Where(text => text.Length > 0)
                .GroupBy(text => text, StringComparer.CurrentCultureIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.CurrentCultureIgnoreCase);
        }


        // === private helpers ===

        // a count with its noun:
        // 1, "seat"                     → "1 seat"
        // 20, "seat"                    → "20 seats"
        // 5, "first wish", "first wishes" → "5 first wishes"
        private static string Count(int count, string one, string? many = null) => count == 1 ? $"1 {one}" : $"{Number(count)} {many ?? one + "s"}";

        // a count in the number format of the current culture
        private static string Number(int value) => value.ToString(CultureInfo.CurrentCulture);
    }
}
