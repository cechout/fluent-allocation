using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using FluentAllocation.Services;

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
    // the participants and the options as read, the lottery settings and the run, and the result with its export;
    // every setting is written to the project file the moment it changes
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

            _session.Opened += Load;
            Load();
        }


        // === tabs ===

        [ObservableProperty]
        public partial int SelectedTabIndex { get; set; }

        // the name of the project, from its file
        [ObservableProperty]
        public partial string Name { get; set; } = string.Empty;

        public ObservableCollection<ListRow> Participants { get; } = [];

        // the editable participant table, a spike next to the read only list
        public ParticipantTableViewModel ParticipantTable { get; } = new ParticipantTableViewModel();

        // the editable options; the participants check their priorities against it, it counts their wishes
        public OptionTableViewModel OptionTable { get; } = new OptionTableViewModel();
        public ObservableCollection<ListRow> Options { get; } = [];

        [ObservableProperty]
        public partial string ParticipantsSummary { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string OptionsSummary { get; set; } = string.Empty;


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

            State = RunState.Running;
            try
            {
                var random = new Random(_newSeed());
                AllocationResult result = await Task.Run(() => AllocationEngine.Allocate(project.Input, project.Rules, random));

                _session.Update(current => current with { Result = result });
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


        // === loading ===

        private void Load()
        {
            _loading = true;
            Project? project = _session.Project;
            Name = project != null ? _session.Name : string.Empty;

            Participants.Clear();
            Options.Clear();
            GroupChoices.Clear();
            GroupChoices.Add(NoGrouping);

            if (project != null)
            {
                Dictionary<int, string> optionNames = project.Input.Options.ToDictionary(option => option.Id, option => NameOf(option.Name));

                foreach (Participant participant in project.Input.Participants)
                {
                    var parts = new List<string> { $"Id {participant.Id}" };
                    parts.AddRange(project.Input.AttributeNames.Select(name => participant.Attributes[name].Text).Where(text => text.Length > 0));
                    if (participant.Priorities.Count > 0) parts.Add("Wishes: " + string.Join(", ", participant.Priorities.Select(id => optionNames[id])));
                    Participants.Add(new ListRow(NameOf(participant.Name), string.Join(" · ", parts)));
                }

                foreach (Option option in project.Input.Options)
                {
                    Options.Add(new ListRow(NameOf(option.Name), $"Id {option.Id} · {Count(option.Capacity, "seat")}"));
                }

                foreach (string name in project.Input.AttributeNames) GroupChoices.Add(name);

                PriorityCount = project.Rules.PriorityCount;
                OptionsPerParticipant = project.Rules.OptionsPerParticipant;
                ProcedureIndex = project.Rules.Procedure == AllocationProcedure.RankByRank ? 1 : 0;
                FillFreeSeats = project.Rules.FillFreeSeats;
                GroupIndex = project.GroupAttribute == null ? 0 : Math.Max(0, GroupChoices.IndexOf(project.GroupAttribute));
            }

            OptionTable.Load(project);
            ParticipantTable.Load(project);
            ParticipantTable.SetOptions(OptionTable.Options);
            ParticipantsSummary = Count(Participants.Count, "participant");
            OptionsSummary = Count(Options.Count, "option");
            State = RunState.Idle;
            ErrorMessage = string.Empty;
            ExportMessage = string.Empty;
            SelectedTabIndex = 0;
            ShowResult();
            _loading = false;
        }

        private void ShowResult()
        {
            ResultRows.Clear();
            AllocationResult? result = _session.Project?.Result;
            HasResult = result != null;
            ExportMessage = string.Empty;
            if (result == null)
            {
                ResultSummary = string.Empty;
                return;
            }

            foreach (Participant participant in _session.Project!.Input.Participants)
            {
                IReadOnlyList<Option> given = result.Assignments[participant];
                string detail = given.Count == 0 ? "Nothing allocated" : string.Join(", ", given.Select(option => NameOf(option.Name)));
                ResultRows.Add(new ListRow(NameOf(participant.Name), detail));
            }

            int complete = result.Assignments.Count - result.Unallocated.Count;
            ResultSummary = result.Unallocated.Count == 0
                ? $"Every participant got all their options ({complete} of {result.Assignments.Count})."
                : $"{complete} of {result.Assignments.Count} participants got all their options; {result.Unallocated.Count} are short.";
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
        }

        private void Save(Func<Project, Project> change)
        {
            try
            {
                _session.Update(change);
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

            // as many option columns as the result fills, even when the setting changed after the run
            int optionColumns = Math.Max(project.Rules.OptionsPerParticipant, project.Result.Assignments.Values.Select(given => given.Count).DefaultIfEmpty(0).Max());

            try
            {
                if (kind == FileKind.Csv) ResultCsvWriter.Write(path, project.Input, project.Result, optionColumns);
                else ResultWorkbookWriter.Write(path, project.Input, project.Result, optionColumns, project.GroupAttribute);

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
