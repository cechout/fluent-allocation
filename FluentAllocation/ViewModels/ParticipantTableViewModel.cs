using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.Models;

namespace FluentAllocation.ViewModels
{
    // a row of the participant table: Id, Name, the attributes, then the priorities, each a cell of its own
    public sealed class ParticipantRow
    {
        public ParticipantRow(IEnumerable<string> cells, IReadOnlyList<string> optionNames)
        {
            Cells = [.. cells.Select(text => new TableCell(text))];
            OptionNames = optionNames;
        }

        public ObservableCollection<TableCell> Cells { get; }

        // what a priority cell suggests while it is edited
        public IReadOnlyList<string> OptionNames { get; }
    }

    // --- revisit: participant table spike ---
    // the table of #38 on WinUI.TableView, to try what it can do: edits stay in memory and are not yet written to
    // the project, the options are not editable yet, and there is no undo; replaced by the real editors once the
    // spike is accepted
    public partial class ParticipantTableViewModel : ObservableObject
    {
        // === fields ===

        private const int FixedColumns = 2; // Id and Name

        private IReadOnlyList<Option> _options = [];
        private bool _checking; // a check marks cells, which must not start another one


        // === state ===

        public ObservableCollection<ParticipantRow> Rows { get; } = [];

        // Id, Name, the attribute names, then Priority 1 to n; a column knows its cell by its index here
        public List<string> ColumnHeaders { get; } = [];

        public int AttributeCount { get; private set; }

        // raised after a load, when the page has to build its columns again
        public event Action? ColumnsChanged;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasProblems))]
        public partial string ProblemSummary { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool HasErrors { get; set; }

        public bool HasProblems => ProblemSummary.Length > 0;

        public bool IsPriorityColumn(int index) => index >= FixedColumns + AttributeCount;


        // === loading ===

        public void Load(Project? project)
        {
            IsExample = false;
            foreach (ParticipantRow row in Rows) Unwatch(row);
            Rows.Clear();
            ColumnHeaders.Clear();

            if (project != null)
            {
                AllocationInput input = project.Input;
                _options = input.Options;
                AttributeCount = input.AttributeNames.Count;
                int priorityColumns = Math.Max(project.Rules.PriorityCount, input.Participants.Select(p => p.Priorities.Count).DefaultIfEmpty(0).Max());

                ColumnHeaders.Add("Id");
                ColumnHeaders.Add("Name");
                ColumnHeaders.AddRange(input.AttributeNames);
                for (int rank = 1; rank <= priorityColumns; rank++) ColumnHeaders.Add($"Priority {rank}");

                Dictionary<int, string> names = input.Options.ToDictionary(option => option.Id, option => option.Name.Text);
                List<string> optionNames = [.. input.Options.Select(option => option.Name.Text).Where(name => name.Length > 0)];

                foreach (Participant participant in input.Participants)
                {
                    var cells = new List<string> { participant.Id.ToString(CultureInfo.CurrentCulture), participant.Name.Text };
                    cells.AddRange(input.AttributeNames.Select(name => participant.Attributes[name].Text));
                    cells.AddRange(Enumerable.Range(0, priorityColumns).Select(rank => rank < participant.Priorities.Count ? names[participant.Priorities[rank]] : string.Empty));

                    var row = new ParticipantRow(cells, optionNames);
                    Watch(row);
                    Rows.Add(row);
                }
            }
            else
            {
                _options = [];
                AttributeCount = 0;
            }

            if (Rows.Count == 0) LoadExamples();

            Check();
            ColumnsChanged?.Invoke();
        }


        // an empty project shows made up rows, so the table can be looked at; one priority names a missing option and
        // one repeats an earlier one, so both frames show
        private void LoadExamples()
        {
            IsExample = true;
            string[] weeks = ["Week 28", "Week 29", "Week 30", "Week 31", "Week 32", "Week 33"];
            _options = weeks.Select((name, index) => new Option(index + 1, new SheetValue(name, name), 3)).ToList();
            AttributeCount = 1;

            ColumnHeaders.Clear();
            ColumnHeaders.AddRange(new[] { "Id", "Name", "Department", "Priority 1", "Priority 2", "Priority 3" });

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

            foreach (string[] cells in examples)
            {
                var row = new ParticipantRow(cells, weeks);
                Watch(row);
                Rows.Add(row);
            }
        }

        // true while the table shows the made up rows of an empty project
        [ObservableProperty]
        public partial bool IsExample { get; set; }


        // === checking ===

        // every cell again after any edit; a first cut, a table of thousands wants only the touched row and its Id
        public void Check()
        {
            _checking = true;
            int errors = 0, warnings = 0;

            Dictionary<string, int> idCounts = Rows
                .Select(row => row.Cells[0].Text.Trim())
                .Where(id => id.Length > 0)
                .GroupBy(id => id)
                .ToDictionary(group => group.Key, group => group.Count());

            foreach (ParticipantRow row in Rows)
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
        }

        private (CellSeverity, string?) CheckCell(ParticipantRow row, int index, Dictionary<string, int> idCounts)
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
        private Option? FindOption(string text)
        {
            return _options.FirstOrDefault(option => string.Equals(option.Name.Text, text, StringComparison.CurrentCultureIgnoreCase))
                ?? (int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int id) ? _options.FirstOrDefault(option => option.Id == id) : null);
        }


        // === private helpers ===

        private void Watch(ParticipantRow row)
        {
            foreach (TableCell cell in row.Cells) cell.PropertyChanged += Cell_PropertyChanged;
        }

        private void Unwatch(ParticipantRow row)
        {
            foreach (TableCell cell in row.Cells) cell.PropertyChanged -= Cell_PropertyChanged;
        }

        private void Cell_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (!_checking && e.PropertyName == nameof(TableCell.Text)) Check();
        }

        private static string Count(int count, string one) => count == 1 ? $"1 {one}" : $"{count} {one}s";
    }
}
