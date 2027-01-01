using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.Models;
using FluentAllocation.ViewModels.Table;

namespace FluentAllocation.ViewModels
{
    // the participants table:
    // the participants to edit, with their attributes and priorities, checked on every edit against the options
    // (Edited tells the project to save the rows)
    public partial class ParticipantTableViewModel : ObservableObject
    {
        // === fields ===

        private const int FixedColumns = 2; // Id and Name

        private IReadOnlyList<(int Id, string Name)> _options = []; // the options a priority may name


        // === constructor ===

        public ParticipantTableViewModel()
        {
            Table = new TableModel("participant", "participants", NewRow);
            Table.Edited += () =>
            {
                Check();
                Edited?.Invoke();
            };
        }


        // === events ===

        public event Action? Edited; // the user changed the rows, once per change; the project saves them
        public event Action? Checked; // raised after every check, so the options can count the wishes again


        // === state ===

        // the columns: "Id", "Name", the attributes, then "Priority 1" to n;
        // a cell of a row has the index of its column here
        public TableModel Table { get; }

        public IReadOnlyList<string> AttributeNames { get; private set; } = [];

        public int AttributeCount => AttributeNames.Count;

        // the message of the problem bar; empty while no cell has a problem
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasProblems))]
        public partial string ProblemSummary { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool HasErrors { get; set; }

        public bool HasProblems => ProblemSummary.Length > 0;

        public bool IsPriorityColumn(int index) => index >= FixedColumns + AttributeCount;

        // the rank of a priority column, from 0
        public int RankOf(TableColumn column) => column.CellIndex - FixedColumns - AttributeCount;


        // === loading ===

        // fills the table with the rows of the project;
        // keepView, after an undo, leaves the search, the sort and the filters as they are while the columns stay the same
        public void Load(Project? project, bool keepView = false)
        {
            ProjectData data = project?.Data ?? ProjectData.Empty;
            AttributeNames = data.AttributeNames;
            int priorityColumns = PriorityColumnsFor(project);

            _options = data.Options
                .Where(option => ProjectData.TryWhole(option.Id, out _))
                .Select(option => (int.Parse(option.Id.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture), option.Name.Text.Trim()))
                .ToList();
            List<string> optionNames = [.. _options.Select(option => option.Name).Where(name => name.Length > 0)];
            List<TableColumn> columns = Columns(data.AttributeNames, priorityColumns, optionNames);

            IEnumerable<TableRow> rows = data.Participants.Select(participant =>
            {
                var cells = new List<TableCell> { new TableCell(participant.Id), new TableCell(participant.Name.Text, participant.Name) };
                cells.AddRange(data.AttributeNames.Select((_, index) =>
                {
                    SheetValue value = index < participant.Attributes.Count ? participant.Attributes[index] : SheetValue.Empty;
                    return new TableCell(value.Text, value);
                }));
                cells.AddRange(Enumerable.Range(0, priorityColumns).Select(rank => new TableCell(rank < participant.Priorities.Count ? participant.Priorities[rank] : string.Empty)));
                return new TableRow(cells);
            });

            if (keepView && columns.Select(column => column.Header).SequenceEqual(Table.Columns.Select(column => column.Header)))
            {
                foreach (TableColumn column in Table.Columns.Where(column => column.Kind == TableColumnKind.Choice)) column.Choices = optionNames;
                Table.ReplaceRows(rows);
            }
            else
            {
                Table.SetColumns(columns);
                Table.SetRows(rows);
            }

            Check();
        }

        // how many priority columns a project shows: as many as its priority count asks for, more where a participant has more:
        // priority count 3, a participant with 5 priorities → 5
        public static int PriorityColumnsFor(Project? project)
        {
            if (project == null) return 0;
            return Math.Max(project.Rules.PriorityCount, project.Data.Participants.Select(participant => participant.Priorities.Count).DefaultIfEmpty(0).Max());
        }

        public int PriorityColumnCount => Table.Columns.Count - FixedColumns - AttributeCount;

        // renames an attribute in place, so the table keeps its view
        // (the project saved the new name already)
        public void RenameAttribute(TableColumn column, string name)
        {
            AttributeNames = AttributeNames.Select(old => old == column.Header ? name : old).ToList();
            Table.RenameColumn(column, name);
        }

        // the rows as the project keeps them: every cell as typed, the priorities without the empty ranks at the end
        public IReadOnlyList<ParticipantEntry> Entries()
        {
            int first = FixedColumns + AttributeCount;
            return Table.Rows.Select(row =>
            {
                List<string> priorities = [.. row.Cells.Skip(first).Select(cell => cell.Text)];
                while (priorities.Count > 0 && priorities[^1].Trim().Length == 0) priorities.RemoveAt(priorities.Count - 1);
                return new ParticipantEntry(row.Cells[0].Text, row.Cells[1].Value, row.Cells.Skip(FixedColumns).Take(AttributeCount).Select(cell => cell.Value).ToList(), priorities);
            }).ToList();
        }

        // the columns of the table; the Id narrow, the name wide (first cut)
        private static List<TableColumn> Columns(IReadOnlyList<string> attributeNames, int priorityColumns, IReadOnlyList<string> optionNames)
        {
            List<TableColumn> columns = [new TableColumn("Id", 0, 0.6, isNumber: true, fitsContent: true), new TableColumn("Name", 1, 2, startsGroup: true)];
            columns.AddRange(attributeNames.Select((name, index) => new TableColumn(name, FixedColumns + index, 1, canRename: true, canRemove: true)));
            columns.AddRange(Enumerable.Range(0, priorityColumns).Select(rank =>
                new TableColumn($"Priority {rank + 1}", FixedColumns + attributeNames.Count + rank, 1, TableColumnKind.Choice, optionNames, startsGroup: rank == 0, canRemove: true)));
            return columns;
        }

        // a new participant gets the next free Id and nothing else:
        // 1, 2 and 7 taken → 8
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

        // checks every cell again after any edit and sums the problems up for the problem bar:
        // 1 error               → "1 error. Errors stop the allocation."
        // 2 errors, 1 warning   → "2 errors, 1 warning. Errors stop the allocation; warnings do not."
        // (first cut: a table of thousands wants only the touched row and its Id checked)
        public void Check()
        {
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
            Checked?.Invoke();
        }

        // the problem of one cell, and how bad it is:
        // - the Id: an error while it is empty, no whole number or used more than once
        // - a priority: an error while no option has its name or its Id, a warning while it repeats an earlier priority of its row
        // - every other cell, and an empty priority: none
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

        // the option a priority names: by its name, whatever the case, or by its Id as in a workbook; null without one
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

        // takes the options as the options table has them at the moment:
        // the priority columns suggest their names, and every priority is checked against them again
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

        // 1 → "1 error"; 3 → "3 errors"
        private static string Count(int count, string one) => count == 1 ? $"1 {one}" : $"{count} {one}s";
    }
}
