using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.Models;
using FluentAllocation.ViewModels.Table;

namespace FluentAllocation.ViewModels
{
    // the participant table:
    // the editable participants with their attributes and priorities, checked on every edit against the options
    //
    // --- revisit: participant table, not yet saved ---
    // the edits of #38 stay in memory and are not yet written to the project, and there is no undo; the project
    // file takes the rows once the table is accepted
    public partial class ParticipantTableViewModel : ObservableObject
    {
        // === fields ===

        private const int FixedColumns = 2; // Id and Name

        private IReadOnlyList<(int Id, string Name)> _options = []; // what a priority may name
        private bool _checking; // a check marks cells, which must not start another one
        private bool _loading; // the rows of a load are checked once at its end, not one by one


        public ParticipantTableViewModel()
        {
            Table = new TableModel("participant", "participants", NewRow);
            Table.Rows.CollectionChanged += Rows_CollectionChanged;
        }


        // === state ===

        // Id, Name, the attributes, then Priority 1 to n; a cell of a row has the index of its column here
        public TableModel Table { get; }

        public int AttributeCount { get; private set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasProblems))]
        public partial string ProblemSummary { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool HasErrors { get; set; }

        public bool HasProblems => ProblemSummary.Length > 0;

        // true while the table shows the made up rows of an empty project
        [ObservableProperty]
        public partial bool IsExample { get; set; }

        public bool IsPriorityColumn(int index) => index >= FixedColumns + AttributeCount;


        // === loading ===

        public void Load(Project? project)
        {
            IsExample = false;
            _loading = true;

            if (project != null && project.Input.Participants.Count > 0)
            {
                AllocationInput input = project.Input;
                _options = input.Options.Select(option => (option.Id, option.Name.Text)).ToList();
                AttributeCount = input.AttributeNames.Count;
                int priorityColumns = Math.Max(project.Rules.PriorityCount, input.Participants.Select(p => p.Priorities.Count).DefaultIfEmpty(0).Max());

                Dictionary<int, string> names = input.Options.ToDictionary(option => option.Id, option => option.Name.Text);
                List<string> optionNames = [.. input.Options.Select(option => option.Name.Text).Where(name => name.Length > 0)];
                Table.SetColumns(Columns(input.AttributeNames, priorityColumns, optionNames));

                Table.SetRows(input.Participants.Select(participant =>
                {
                    var cells = new List<string> { participant.Id.ToString(CultureInfo.CurrentCulture), participant.Name.Text };
                    cells.AddRange(input.AttributeNames.Select(name => participant.Attributes[name].Text));
                    cells.AddRange(Enumerable.Range(0, priorityColumns).Select(rank => rank < participant.Priorities.Count ? names[participant.Priorities[rank]] : string.Empty));
                    return new TableRow(cells);
                }));
            }
            else
            {
                LoadExamples();
            }

            _loading = false;
            Check();
        }

        // an empty project shows made up rows, so the table can be looked at; one priority names a missing option and
        // one repeats an earlier one, so both marks show
        private void LoadExamples()
        {
            IsExample = true;
            string[] weeks = ["Week 28", "Week 29", "Week 30", "Week 31", "Week 32", "Week 33"];
            _options = weeks.Select((name, index) => (index + 1, name)).ToList();
            AttributeCount = 1;
            Table.SetColumns(Columns(new[] { "Department" }, 3, weeks));

            string[][] examples =
            [
                ["1", "Alex Baker", "Sales", "Week 31", "Week 32", "Week 30"],
                ["2", "Sam Carter", "Support", "Week 32", "Week 33", "Week 28"],
                ["3", "Jordan Ellis", "Finance", "Week 28", "Week 31", "Week 32"],
                ["4", "Taylor Grant", "Sales", "Week 31", "Week 40", "Week 33"],
                ["5", "Morgan Reed", "Support", "Week 33", "Week 28", "Week 31"],
                ["6", "Casey Hill", "Sales", "Week 28", "Week 30", "Week 28"],
                ["7", "Riley Moss", "Finance", "Week 29", "Week 31", "Week 32"],
                ["8", "Jamie Park", "Support", "Week 30", "Week 28", "Week 31"],
                ["9", "Drew Quinn", "Sales", "Week 32", "Week 31", "Week 30"],
                ["10", "Avery Stone", "Finance", "Week 31", "Week 33", "Week 32"]
            ];
            Table.SetRows(examples.Select(cells => new TableRow(cells)));
        }

        // the Id narrow, the name wide; first cut
        private static List<TableColumn> Columns(IReadOnlyList<string> attributeNames, int priorityColumns, IReadOnlyList<string> optionNames)
        {
            List<TableColumn> columns = [new TableColumn("Id", 0, 0.6), new TableColumn("Name", 1, 2)];
            columns.AddRange(attributeNames.Select((name, index) => new TableColumn(name, FixedColumns + index, 1)));
            columns.AddRange(Enumerable.Range(0, priorityColumns).Select(rank =>
                new TableColumn($"Priority {rank + 1}", FixedColumns + attributeNames.Count + rank, 1, TableColumnKind.Choice, optionNames, startsGroup: rank == 0)));
            return columns;
        }

        // a new participant gets the next free Id and nothing else
        private TableRow NewRow()
        {
            int next = Table.Rows
                .Select(row => int.TryParse(row.Cells[0].Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int id) ? id : 0)
                .DefaultIfEmpty(0)
                .Max() + 1;
            var cells = new List<string> { next.ToString(CultureInfo.CurrentCulture) };
            cells.AddRange(Enumerable.Repeat(string.Empty, Table.Columns.Count - 1));
            return new TableRow(cells);
        }


        // === checking ===

        // every cell again after any edit; a first cut, a table of thousands wants only the touched row and its Id
        public void Check()
        {
            _checking = true;
            int errors = 0, warnings = 0;

            Dictionary<string, int> idCounts = Table.Rows
                .Select(row => row.Cells[0].Text.Trim())
                .Where(id => id.Length > 0)
                .GroupBy(id => id)
                .ToDictionary(group => group.Key, group => group.Count());

            foreach (TableRow row in Table.Rows)
            {
                for (int index = 0; index < row.Cells.Count; index++)
                {
                    (CellSeverity severity, string? problem) = CheckCell(row, index, idCounts);
                    row.Cells[index].Mark(severity, problem);
                    if (severity == CellSeverity.Error) errors++;
                    else if (severity == CellSeverity.Warning) warnings++;
                }
            }

            HasErrors = errors > 0;
            ProblemSummary = (errors, warnings) switch
            {
                (0, 0) => string.Empty,
                (_, 0) => $"{Count(errors, "error")}. Errors stop the allocation.",
                (0, _) => $"{Count(warnings, "warning")}. Warnings do not stop the allocation.",
                _ => $"{Count(errors, "error")}, {Count(warnings, "warning")}. Errors stop the allocation; warnings do not."
            };
            _checking = false;
            Checked?.Invoke();
        }

        // after every check, so the options can count the wishes again
        public event Action? Checked;

        private (CellSeverity, string?) CheckCell(TableRow row, int index, Dictionary<string, int> idCounts)
        {
            string text = row.Cells[index].Text.Trim();

            if (index == 0)
            {
                if (text.Length == 0) return (CellSeverity.Error, "The Id is empty.");
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out _)) return (CellSeverity.Error, $"\"{text}\" is not a whole number.");
                if (idCounts[text] > 1) return (CellSeverity.Error, $"Id {text} is used {idCounts[text]} times.");
                return (CellSeverity.None, null);
            }

            if (!IsPriorityColumn(index) || text.Length == 0) return (CellSeverity.None, null);

            if (FindOption(text) == null) return (CellSeverity.Error, $"No option is called \"{text}\".");

            int first = FixedColumns + AttributeCount;
            for (int earlier = first; earlier < index; earlier++)
            {
                if (string.Equals(row.Cells[earlier].Text.Trim(), text, StringComparison.CurrentCultureIgnoreCase))
                {
                    return (CellSeverity.Warning, $"Repeats priority {earlier - first + 1}; it will be skipped.");
                }
            }

            return (CellSeverity.None, null);
        }

        // a priority names an option by its name, or by its Id as in a workbook
        private (int Id, string Name)? FindOption(string text)
        {
            foreach ((int Id, string Name) option in _options)
            {
                if (string.Equals(option.Name, text, StringComparison.CurrentCultureIgnoreCase)) return option;
            }
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int id)) return null;
            foreach ((int Id, string Name) option in _options)
            {
                if (option.Id == id) return option;
            }
            return null;
        }


        // === options ===

        // the options as the options table has them now: the priority columns suggest their names, and every
        // priority is checked against them again
        public void SetOptions(IReadOnlyList<(int Id, string Name)> options)
        {
            if (options.SequenceEqual(_options)) return;
            _options = options;
            List<string> names = [.. options.Select(option => option.Name).Where(name => name.Length > 0)];
            foreach (TableColumn column in Table.Columns.Where(column => column.Kind == TableColumnKind.Choice)) column.Choices = names;
            Check();
        }

        // the priorities of every participant, in rank order, as typed
        public IEnumerable<IReadOnlyList<string>> Priorities()
        {
            int first = FixedColumns + AttributeCount;
            return Table.Rows.Select(row => (IReadOnlyList<string>)row.Cells.Skip(first).Select(cell => cell.Text.Trim()).ToList());
        }

        // the columns the rows can be grouped by: the attributes
        public IEnumerable<TableColumn> GroupColumns => Table.Columns.Skip(FixedColumns).Take(AttributeCount);


        // === private helpers ===

        private void Rows_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null) foreach (TableRow row in e.OldItems) Unwatch(row);
            if (e.NewItems != null) foreach (TableRow row in e.NewItems) Watch(row);
            if (!_checking && !_loading) Check();
        }

        private void Watch(TableRow row)
        {
            foreach (TableCell cell in row.Cells) cell.PropertyChanged += Cell_PropertyChanged;
        }

        private void Unwatch(TableRow row)
        {
            foreach (TableCell cell in row.Cells) cell.PropertyChanged -= Cell_PropertyChanged;
        }

        private void Cell_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!_checking && e.PropertyName == nameof(TableCell.Text)) Check();
        }

        private static string Count(int count, string one) => count == 1 ? $"1 {one}" : $"{count} {one}s";
    }
}
