using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using FluentAllocation.Services;
using FluentAllocation.ViewModels.Table;

namespace FluentAllocation.ViewModels
{
    public enum RunState
    {
        Idle,
        Running,
        Failed
    }

    public sealed record ListRow(string Title, string Detail);

    // the project page and its four tabs:
    // the participants and the options to edit, the lottery settings and the run, and the result with its export;
    // every edit and every setting is written to the project file the moment it changes, and can be undone
    //
    // the run goes to the thread pool, so the window keeps responding during a large one
    public partial class ProjectViewModel : ObservableObject
    {
        // === fields ===

        public const int ResultTab = 3;
        private const string NoGrouping = "None";

        private readonly ProjectSession _session;
        private readonly IFileDialogService _fileDialogs;
        private readonly Func<int> _newSeed;
        private bool _loading; // while the properties are filled from the project, they write nothing back


        // === constructor ===

        // newSeed gives the seed of a run; the app draws a fresh one each time, a test a fixed one
        public ProjectViewModel(ProjectSession session, IFileDialogService fileDialogs, Func<int>? newSeed = null)
        {
            _session = session;
            _fileDialogs = fileDialogs;
            _newSeed = newSeed ?? (() => Random.Shared.Next());

            OptionTable.OptionsChanged += () => ParticipantTable.SetOptions(OptionTable.Options);
            ParticipantTable.Checked += () => OptionTable.CountWishes(ParticipantTable.Priorities(), ParticipantTable.Table.Rows.Count);
            ParticipantTable.Edited += SaveTables;
            OptionTable.Edited += SaveTables;
            ParticipantTable.Table.Rename = RenameAttribute;
            ParticipantTable.Table.Remove = RemoveAttribute;

            _session.Opened += Load;
            _session.Reverted += Revert;
            _session.Changed += UpdateHistory;
            _session.Renamed += () => Name = _session.Name;
            Load();
        }


        // === tabs ===

        [ObservableProperty]
        public partial int SelectedTabIndex { get; set; }

        // the name of the project, from its file
        [ObservableProperty]
        public partial string Name { get; set; } = string.Empty;

        // renames the file; the reason when that is not possible, null when it was done
        public string? Rename(string name)
        {
            try
            {
                _session.Rename(name);
                return null;
            }
            catch (AllocationException exception)
            {
                return exception.Message;
            }
        }

        // the editable participants; they check their priorities against the options
        public ParticipantTableViewModel ParticipantTable { get; } = new ParticipantTableViewModel();

        // the editable options; they count the wishes of the participants
        public OptionTableViewModel OptionTable { get; } = new OptionTableViewModel();


        // === undo ===

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
        public partial bool CanUndo { get; set; }

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RedoCommand))]
        public partial bool CanRedo { get; set; }


        // === lottery ===

        // --- the two counts ---
        // doubles, since that is what a NumberBox binds; each is put back on a whole number from 0

        [ObservableProperty]
        public partial double PriorityCount { get; set; }

        [ObservableProperty]
        public partial double OptionsPerParticipant { get; set; }

        // the index of the combo box item, in the order of AllocationProcedure
        [ObservableProperty]
        public partial int ProcedureIndex { get; set; }

        [ObservableProperty]
        public partial bool FillFreeSeats { get; set; }

        partial void OnPriorityCountChanged(double value) => Whole(value, whole => PriorityCount = whole);

        // whether the participants have a priority column to remove
        [ObservableProperty]
        public partial bool HasPriorityColumns { get; private set; }

        // === attributes ===

        // a new empty attribute after the others, named "Attribute n"; its name, so the page can open it for renaming
        public string AddAttribute()
        {
            IReadOnlyList<string> names = ParticipantTable.AttributeNames;
            string name = Enumerable.Range(1, names.Count + 1).Select(number => $"Attribute {number}").First(candidate => Problem(candidate, null) == null);
            List<ParticipantEntry> participants = [.. ParticipantTable.Entries().Select(entry =>
                entry with { Attributes = entry.Attributes.Append(SheetValue.Empty).ToList() })];
            Save(project => project.WithData(new ProjectData(names.Append(name).ToList(), participants, OptionTable.Entries())));
            Revert();
            return name;
        }

        // the reason a name cannot be taken, or null; the column keeps its view, so nothing is loaded again
        public string? RenameAttribute(TableColumn column, string name)
        {
            string trimmed = name.Trim();
            if (trimmed == column.Header) return null;
            if (Problem(trimmed, column.Header) is string problem) return problem;

            string old = column.Header;
            List<string> names = [.. ParticipantTable.AttributeNames.Select(attribute => attribute == old ? trimmed : attribute)];
            Save(project => project.WithData(new ProjectData(names, ParticipantTable.Entries(), OptionTable.Entries())) with
            {
                GroupAttribute = project.GroupAttribute == old ? trimmed : project.GroupAttribute
            });
            ParticipantTable.RenameAttribute(column, trimmed);
            _loading = true;
            LoadRules(_session.Project); // the group choices of the lottery carry the new name
            _loading = false;
            return null;
        }

        // an attribute goes with every value in it, as one step to undo
        public void RemoveAttribute(TableColumn column)
        {
            int index = ParticipantTable.AttributeNames.ToList().IndexOf(column.Header);
            if (index < 0) return;
            List<string> names = [.. ParticipantTable.AttributeNames.Where((_, at) => at != index)];
            List<ParticipantEntry> participants = [.. ParticipantTable.Entries().Select(entry =>
                entry with { Attributes = entry.Attributes.Where((_, at) => at != index).ToList() })];
            string removed = column.Header;
            Save(project => project.WithData(new ProjectData(names, participants, OptionTable.Entries())) with
            {
                GroupAttribute = project.GroupAttribute == removed ? null : project.GroupAttribute
            });
            Revert();
        }

        // a column title is taken once: no other attribute, Id, Name or a priority, whatever the case
        private string? Problem(string name, string? renamed)
        {
            if (name.Length == 0) return "An attribute needs a name.";
            bool taken = ParticipantTable.Table.Columns.Any(column => column.Header != renamed && string.Equals(column.Header, name, StringComparison.CurrentCultureIgnoreCase))
                || Regex.IsMatch(name, @"^priority\s*\d+$", RegexOptions.IgnoreCase);
            return taken ? $"There is a column called \"{name}\" already." : null;
        }


        // === priorities ===

        // one more priority column, from the participants
        public void AddPriority() => PriorityCount = ParticipantTable.PriorityColumnCount + 1;

        // the last priority column goes, with what was picked in it, as one step to undo
        public void RemovePriority()
        {
            int count = ParticipantTable.PriorityColumnCount - 1;
            if (count < 0) return;
            List<ParticipantEntry> participants = [.. ParticipantTable.Entries().Select(entry =>
                entry with { Priorities = entry.Priorities.Take(count).ToList() })];
            var data = new ProjectData(ParticipantTable.AttributeNames, participants, OptionTable.Entries());
            Save(project => project.WithData(data) with { Rules = project.Rules with { PriorityCount = count } });
            Revert();
        }
        partial void OnOptionsPerParticipantChanged(double value) => Whole(value, whole => OptionsPerParticipant = whole);
        partial void OnProcedureIndexChanged(int value) => SaveRules();
        partial void OnFillFreeSeatsChanged(bool value) => SaveRules();

        public AllocationProcedure Procedure => ProcedureIndex == 1 ? AllocationProcedure.RankByRank : AllocationProcedure.LotteryNumber;


        // === run state ===

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsRunning), nameof(IsFailed), nameof(IsFormEnabled))]
        [NotifyCanExecuteChangedFor(nameof(AllocateCommand))]
        public partial RunState State { get; set; }

        [ObservableProperty]
        public partial string ErrorMessage { get; set; } = string.Empty;

        public bool IsIdle => State == RunState.Idle;
        public bool IsRunning => State == RunState.Running;
        public bool IsFailed => State == RunState.Failed;
        public bool IsFormEnabled => State != RunState.Running;


        // === result ===

        public ObservableCollection<ListRow> ResultRows { get; } = [];
        public ObservableCollection<string> GroupChoices { get; } = [];

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasNoResult))]
        [NotifyCanExecuteChangedFor(nameof(ExportWorkbookCommand), nameof(ExportCsvCommand))]
        public partial bool HasResult { get; set; }

        public bool HasNoResult => !HasResult;

        [ObservableProperty]
        public partial string ResultSummary { get; set; } = string.Empty;

        [ObservableProperty]
        public partial int GroupIndex { get; set; }

        partial void OnGroupIndexChanged(int value)
        {
            if (_loading || value < 0 || value >= GroupChoices.Count) return;

            string? attribute = value == 0 ? null : GroupChoices[value];
            Save(project => project with { GroupAttribute = attribute });
        }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasExportMessage))]
        public partial string ExportMessage { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool ExportFailed { get; set; }

        public bool HasExportMessage => ExportMessage.Length > 0;


        // === commands ===

        [RelayCommand(CanExecute = nameof(IsIdle))]
        private async Task AllocateAsync()
        {
            Project? project = _session.Project;
            if (project == null) return;

            if (ParticipantTable.HasErrors || OptionTable.HasErrors)
            {
                Fail("The participants or the options have errors; they are marked in their tables.");
                return;
            }

            State = RunState.Running;
            try
            {
                var random = new Random(_newSeed());
                AllocationInput input = project.Data.ToInput();
                AllocationResult result = await Task.Run(() => AllocationEngine.Allocate(input, project.Rules, random));

                _session.Update(current => current with { Result = ProjectResult.From(result) });
                ShowResult();
                State = RunState.Idle;
                SelectedTabIndex = ResultTab;
            }
            catch (AllocationException exception)
            {
                Fail(exception.Message);
            }
            catch (Exception exception)
            {
                // nothing the engine knows to explain; the raw message is still more than nothing
                Fail($"Something unexpected went wrong: {exception.Message}");
            }
        }

        // a click on the error brings the allocate button back
        [RelayCommand]
        private void DismissError()
        {
            State = RunState.Idle;
            ErrorMessage = string.Empty;
        }

        [RelayCommand(CanExecute = nameof(HasResult))]
        private Task ExportWorkbookAsync() => ExportAsync(FileKind.Workbook);

        [RelayCommand(CanExecute = nameof(HasResult))]
        private Task ExportCsvAsync() => ExportAsync(FileKind.Csv);

        [RelayCommand(CanExecute = nameof(CanUndo))]
        private void Undo() => Try(_session.Undo);

        [RelayCommand(CanExecute = nameof(CanRedo))]
        private void Redo() => Try(_session.Redo);


        // === loading ===

        private void Load()
        {
            _loading = true;
            Project? project = _session.Project;
            Name = project != null ? _session.Name : string.Empty;

            LoadRules(project);
            OptionTable.Load(project);
            ParticipantTable.Load(project);
            ParticipantTable.SetOptions(OptionTable.Options);
            HasPriorityColumns = ParticipantTable.PriorityColumnCount > 0;
            State = RunState.Idle;
            ErrorMessage = string.Empty;
            ExportMessage = string.Empty;
            SelectedTabIndex = 0;
            ShowResult();
            UpdateHistory();
            _loading = false;
        }

        // an undo or a redo: the project again, on the tab that is open, with the search, sort and filters kept
        private void Revert()
        {
            _loading = true;
            Project? project = _session.Project;
            LoadRules(project);
            OptionTable.Load(project, keepView: true);
            ParticipantTable.Load(project, keepView: true);
            ParticipantTable.SetOptions(OptionTable.Options);
            HasPriorityColumns = ParticipantTable.PriorityColumnCount > 0;
            ShowResult();
            _loading = false;
        }

        private void LoadRules(Project? project)
        {
            GroupChoices.Clear();
            GroupChoices.Add(NoGrouping);
            if (project == null) return;

            foreach (string name in project.Data.AttributeNames) GroupChoices.Add(name);
            PriorityCount = project.Rules.PriorityCount;
            OptionsPerParticipant = project.Rules.OptionsPerParticipant;
            ProcedureIndex = project.Rules.Procedure == AllocationProcedure.RankByRank ? 1 : 0;
            FillFreeSeats = project.Rules.FillFreeSeats;
            GroupIndex = project.GroupAttribute == null ? 0 : Math.Max(0, GroupChoices.IndexOf(project.GroupAttribute));
        }

        private void UpdateHistory()
        {
            CanUndo = _session.CanUndo;
            CanRedo = _session.CanRedo;
        }

        // the result over the data as it is now; the numbers of the summary are those of the run
        private void ShowResult()
        {
            ResultRows.Clear();
            Project? project = _session.Project;
            ProjectResult? saved = project?.Result;
            HasResult = saved != null;
            ExportMessage = string.Empty;
            if (project == null || saved == null)
            {
                ResultSummary = string.Empty;
                return;
            }

            AllocationInput input = project.Data.ToInput();
            AllocationResult result = saved.For(input);
            foreach (Participant participant in input.Participants)
            {
                IReadOnlyList<Option> given = result.Assignments[participant];
                string detail = given.Count == 0 ? "Nothing allocated" : string.Join(", ", given.Select(option => NameOf(option.Name)));
                ResultRows.Add(new ListRow(NameOf(participant.Name), detail));
            }

            int all = saved.Assignments.Count;
            string summary = saved.Unallocated.Count == 0
                ? $"Every participant got all their options ({saved.Complete} of {all})."
                : $"{saved.Complete} of {all} participants got all their options; {(saved.Unallocated.Count == 1 ? "1 is" : $"{saved.Unallocated.Count} are")} short.";
            ResultSummary = saved.DataChanged ? $"{summary} The participants or the options changed since; allocate again to include the changes." : summary;
        }


        // === saving ===

        private void Whole(double value, Action<double> set)
        {
            double whole = double.IsNaN(value) || value < 0 ? 0 : Math.Round(value);
            if (whole != value) set(whole); // comes back through here once whole
            else SaveRules();
        }

        private void SaveRules()
        {
            if (_loading) return;

            var rules = new AllocationRules
            {
                PriorityCount = (int)PriorityCount,
                OptionsPerParticipant = (int)OptionsPerParticipant,
                Procedure = Procedure,
                FillFreeSeats = FillFreeSeats
            };
            Save(project => project with { Rules = rules });

            // the participants show as many priority columns as the count asks for
            Project? saved = _session.Project;
            if (saved != null && ParticipantTable.PriorityColumnCount != ParticipantTableViewModel.PriorityColumnsFor(saved)) ParticipantTable.Load(saved, keepView: true);
            HasPriorityColumns = ParticipantTable.PriorityColumnCount > 0;
        }

        // the tables as they are now, after every edit of the user
        private void SaveTables()
        {
            var data = new ProjectData(ParticipantTable.AttributeNames, ParticipantTable.Entries(), OptionTable.Entries());
            Save(project => project.WithData(data));
            ShowResult();
        }

        private void Save(Func<Project, Project> change) => Try(() => _session.Update(change));

        // a save that fails shows its error on the lottery tab; the change is kept in memory
        private void Try(Action action)
        {
            try
            {
                action();
            }
            catch (AllocationException exception)
            {
                Fail(exception.Message);
            }
        }

        private void Fail(string message)
        {
            ErrorMessage = message;
            State = RunState.Failed;
        }


        // === export ===

        private async Task ExportAsync(FileKind kind)
        {
            Project? project = _session.Project;
            if (project?.Result == null) return;

            string? path = await _fileDialogs.PickToSaveAsync(kind, $"{_session.Name} result");
            if (path == null) return;

            AllocationInput input = project.Data.ToInput();
            AllocationResult result = project.Result.For(input);

            // as many option columns as the result fills, even when the setting changed after the run
            int optionColumns = Math.Max(project.Rules.OptionsPerParticipant, result.Assignments.Values.Select(given => given.Count).DefaultIfEmpty(0).Max());

            try
            {
                if (kind == FileKind.Csv) ResultCsvWriter.Write(path, input, result, optionColumns);
                else ResultWorkbookWriter.Write(path, input, result, optionColumns, project.GroupAttribute);

                ExportFailed = false;
                ExportMessage = $"Saved to {path}";
            }
            catch (AllocationException exception)
            {
                ExportFailed = true;
                ExportMessage = exception.Message;
            }
        }


        // === private helpers ===

        private static string NameOf(SheetValue name) => name.Text.Length == 0 ? "(no name)" : name.Text;

        private static string Count(int count, string one) => count == 1 ? $"1 {one}" : $"{count} {one}s";
    }
}
