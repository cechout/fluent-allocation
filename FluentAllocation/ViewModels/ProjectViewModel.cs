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
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.ViewModels.Table;

namespace FluentAllocation.ViewModels
{
    // the state of the run area: idle shows the allocate-button, running the progress, failed the error-button
    public enum RunState
    {
        Idle,
        Running,
        Failed
    }

    // what a new run does with the options set by hand
    public enum KeepByHand
    {
        Keep, // reserved before the draw
        Discard, // drawn again like the rest
        Cancel // no run
    }

    // the view model of the project page:
    // one project, on the session of its tab;
    // every edit and every setting is written to the project file the moment it changes, and can be undone
    // - the file title row: the name of the project file, renaming, undo and redo
    // - the steps: the step shown
    // - the Participants step and the Options step: the two tables to edit, with the attributes and the priorities as columns
    // - the Lottery step: the settings and the run
    // - the Result step: the result, the options set by hand in it, the export
    //
    // the run goes to the thread pool, so the window keeps responding during a large one
    public partial class ProjectViewModel : ObservableObject
    {
        // === fields ===

        public const int ResultTab = 3; // the index of the Result step in the steps

        private readonly ProjectSession _session;
        private readonly IFileDialogService _fileDialogs;
        private readonly Func<int> _newSeed; // gives a fresh seed
        private bool _followingCount; // a value set from code is saved by what set it (the counted wishes, the seed)
        private bool _loading; // the properties are filled from the project and write nothing back
        private readonly IProjectViews? _views; // how each project was looked at, by its path; null in a test that does not ask for it
        private string? _viewPath; // the file the view is kept for; follows a rename
        private string? _optionGroup; // the option column the result is grouped by, for this session


        // === constructor ===

        // newSeed: gives the seed of a run; a fresh one each time unless a test fixes it
        // views: keeps how each project was looked at; none in a test that does not ask for it
        public ProjectViewModel(ProjectSession session, IFileDialogService fileDialogs, Func<int>? newSeed = null, IProjectViews? views = null)
        {
            _session = session;
            _fileDialogs = fileDialogs;
            _newSeed = newSeed ?? (() => Random.Shared.Next());
            _views = views;

            OptionTable.OptionsChanged += () => ParticipantTable.SetOptions(OptionTable.Options);
            ParticipantTable.Checked += () => OptionTable.CountWishes(ParticipantTable.Priorities(), ParticipantTable.Table.Rows.Count);
            ParticipantTable.Edited += SaveTables;
            OptionTable.Edited += SaveTables;
            ParticipantTable.Table.Rename = RenameAttribute;
            ParticipantTable.Table.Remove = RemoveColumn;
            Result.ParticipantTable.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TableModel.GroupColumn)) SaveGroup();
            };
            Result.OptionEdited += SetOption;

            foreach ((string _, TableModel table) in ViewTables) table.ViewChanged += SaveView;
            Result.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ResultViewModel.View)) SaveView();
            };

            _session.Opened += Load;
            _session.Reverted += Revert;
            _session.Changed += UpdateHistory;
            _session.Renamed += () =>
            {
                Name = _session.Name;
                MoveView();
            };
            Load();
        }


        // === file title row ===

        // the name of the project, from its file
        [ObservableProperty]
        public partial string Name { get; set; } = string.Empty;

        // renames the project file;
        // the reason where the file cannot take the name, null once it is renamed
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

        // --- undo-button and redo-button ---
        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
        public partial bool CanUndo { get; set; }

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RedoCommand))]
        public partial bool CanRedo { get; set; }

        [RelayCommand(CanExecute = nameof(CanUndo))]
        private void Undo() => Try(_session.Undo);

        [RelayCommand(CanExecute = nameof(CanRedo))]
        private void Redo() => Try(_session.Redo);


        // === steps ===

        // the index of the step shown, in the order of the steps; kept with the view of the project
        [ObservableProperty]
        public partial int SelectedTabIndex { get; set; }

        partial void OnSelectedTabIndexChanged(int value) => SaveView();


        // === Participants step ===

        // the participants to edit; they check their priorities against the options
        public ParticipantTableViewModel ParticipantTable { get; } = new ParticipantTableViewModel();

        // --- attributes ---
        // adds an empty attribute after the others and answers its name, so the page can open it for renaming;
        // it is named "Attribute n", with the first n no column has:
        // no attribute                → "Attribute 1"
        // "Attribute 1" and "Team"    → "Attribute 2"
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

        // renames an attribute from its column title;
        // the reason where the name cannot be taken, null once it is renamed or left as it was
        // (the column keeps its view, so nothing is loaded again)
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

        // "Remove column" of a column menu: removes an attribute or a priority column
        public void RemoveColumn(TableColumn column)
        {
            if (ParticipantTable.IsPriorityColumn(column.CellIndex)) RemovePriority(ParticipantTable.RankOf(column));
            else RemoveAttribute(column);
        }

        // removes an attribute with every value in it, as one step to undo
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

        // why an attribute cannot be called name, or null;
        // a column title is taken once, whatever the case: by another attribute, by "Id", by "Name" or by a priority
        // ""                               → "An attribute needs a name."
        // "name", beside the column "Name" → "There is a column called "name" already."
        // "priority 7"                     → "There is a column called "priority 7" already.", also without such a column
        // (renamed is the column title being renamed, which may keep its name in another case)
        private string? Problem(string name, string? renamed)
        {
            if (name.Length == 0) return "An attribute needs a name.";
            bool taken = ParticipantTable.Table.Columns.Any(column => column.Header != renamed && string.Equals(column.Header, name, StringComparison.CurrentCultureIgnoreCase))
                || Regex.IsMatch(name, @"^priority\s*\d+$", RegexOptions.IgnoreCase);
            return taken ? $"There is a column called \"{name}\" already." : null;
        }

        // --- priorities ---
        // "Add priority": one more priority column
        public void AddPriority() => PriorityCount = ParticipantTable.PriorityColumnCount + 1;

        // removes the priority column of a rank with what was picked in it, as one step to undo;
        // the ranks after it move up
        public void RemovePriority(int rank)
        {
            int count = ParticipantTable.PriorityColumnCount - 1;
            if (count < 0 || rank < 0 || rank > count) return;
            List<ParticipantEntry> participants = [.. ParticipantTable.Entries().Select(entry =>
                entry with { Priorities = entry.Priorities.Where((_, at) => at != rank).ToList() })];
            var data = new ProjectData(ParticipantTable.AttributeNames, participants, OptionTable.Entries());
            Save(project => project.WithData(data) with { Rules = project.Rules with { PriorityCount = count } });
            Revert();
        }


        // === Options step ===

        // the options to edit; they count the wishes of the participants
        public OptionTableViewModel OptionTable { get; } = new OptionTableViewModel();


        // === Lottery step ===

        // --- the two counts ---
        // doubles, since that is what a NumberBox binds; each is put back on a whole number from 0

        [ObservableProperty]
        public partial double PriorityCount { get; set; }

        [ObservableProperty]
        public partial double OptionsPerParticipant { get; set; }

        partial void OnPriorityCountChanged(double oldValue, double newValue)
        {
            // all counted stays all, fewer stay fewer, but never more than there are:
            // 3 of 3, a fourth priority added → 4 of 4
            // 2 of 3, a fourth priority added → 2 of 4
            // 3 of 4, down to 2 priorities    → 2 of 2
            // (saved with the count below)
            if (CountedWishes >= oldValue || CountedWishes > newValue)
            {
                _followingCount = true;
                CountedWishes = newValue;
                _followingCount = false;
            }
            OnPropertyChanged(nameof(CountedWishesText));
            OnPropertyChanged(nameof(HasPriorities));
            Whole(newValue, whole => PriorityCount = whole);
        }

        // the options every participant needs go on to the seats bar
        partial void OnOptionsPerParticipantChanged(double value)
        {
            OptionTable.SetNeededEach((int)Math.Max(0, Math.Round(double.IsNaN(value) ? 0 : value)));
            Whole(value, whole => OptionsPerParticipant = whole);
        }

        // --- priorities that count ---
        // how many of the priorities count, from the first, on a slider up to all of them;
        // all is kept as all, so a priority added later counts too
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CountedWishesText))]
        public partial double CountedWishes { get; set; }

        // the value left of the slider:
        // no priority → "None"
        // 3 of 3      → "All 3"
        // 2 of 3      → "2 of 3"
        public string CountedWishesText => PriorityCount <= 0 ? "None" : CountedWishes >= PriorityCount ? $"All {PriorityCount:0}" : $"{CountedWishes:0} of {PriorityCount:0}";

        public bool HasPriorities => PriorityCount > 0;

        partial void OnCountedWishesChanged(double value)
        {
            if (!_followingCount) Whole(value, whole => CountedWishes = whole);
        }

        // --- procedure and free seats ---
        // the index of the combo box choice, in the order of AllocationProcedure
        [ObservableProperty]
        public partial int ProcedureIndex { get; set; }

        public AllocationProcedure Procedure => ProcedureIndex == 1 ? AllocationProcedure.RankByRank : AllocationProcedure.LotteryNumber;

        partial void OnProcedureIndexChanged(int value) => SaveRules();

        [ObservableProperty]
        public partial bool FillFreeSeats { get; set; }

        partial void OnFillFreeSeatsChanged(bool value) => SaveRules();

        // --- the fixed seed ---
        // on, every run draws with the same seed, so a lottery can be repeated;
        // turned on, it starts with the seed of the last run

        [ObservableProperty]
        public partial bool UseFixedSeed { get; set; }

        [ObservableProperty]
        public partial double FixedSeed { get; set; } = double.NaN;

        // the switch of the fixed seed: turned on without a seed, it takes the seed of the last run, else a fresh one
        partial void OnUseFixedSeedChanged(bool value)
        {
            if (value && double.IsNaN(FixedSeed))
            {
                _followingCount = true; // saved once below, with the switch
                FixedSeed = _session.Project?.Result?.Seed ?? _newSeed();
                _followingCount = false;
            }
            SaveSeed();
        }

        // the seed box: its value is put on a whole number from 0, an empty box stays empty:
        // 12.6 → 13
        // -5   → 0
        partial void OnFixedSeedChanged(double value)
        {
            if (_followingCount) return;
            double whole = double.IsNaN(value) ? double.NaN : Math.Clamp(Math.Round(value), 0, int.MaxValue);
            if (!whole.Equals(value)) FixedSeed = whole; // comes back through here once whole
            else SaveSeed();
        }

        // saves the fixed seed with the project: the seed while the switch is on, none while it is off
        private void SaveSeed()
        {
            if (_loading) return;
            int? seed = UseFixedSeed && !double.IsNaN(FixedSeed) ? (int)FixedSeed : null;
            if (_session.Project?.FixedSeed != seed) Save(project => project with { FixedSeed = seed });
        }

        // --- run area ---
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsRunning), nameof(IsFailed), nameof(IsFormEnabled))]
        [NotifyCanExecuteChangedFor(nameof(AllocateCommand))]
        public partial RunState State { get; set; }

        // the message of the error-button
        [ObservableProperty]
        public partial string ErrorMessage { get; set; } = string.Empty;

        public bool IsIdle => State == RunState.Idle;
        public bool IsRunning => State == RunState.Running;
        public bool IsFailed => State == RunState.Failed;
        public bool IsFormEnabled => State != RunState.Running;

        // set by the page: asks whether a new run keeps the options set by hand, which that many participants have;
        // without it they are kept
        public Func<int, Task<KeepByHand>>? AskKeepByHand { get; set; }

        // allocate-button:
        // runs the allocation on the thread pool, saves its result with its seed and moves on to the Result step;
        // tables with errors, or a run that fails, show the reason in the error-button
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

            // options set by hand are kept for the draw, or dropped, as the user says;
            // no answer runs nothing
            IReadOnlyDictionary<int, IReadOnlyList<int>>? pinned = null;
            IReadOnlyDictionary<int, IReadOnlyList<int>> handSet = project.Result?.HandSet() ?? new Dictionary<int, IReadOnlyList<int>>();
            if (handSet.Count > 0)
            {
                KeepByHand answer = AskKeepByHand == null ? KeepByHand.Keep : await AskKeepByHand(handSet.Count);
                if (answer == KeepByHand.Cancel) return;
                if (answer == KeepByHand.Keep) pinned = handSet;
            }

            State = RunState.Running;
            try
            {
                int seed = project.FixedSeed ?? _newSeed();
                var random = new Random(seed);
                AllocationInput input = project.Data.ToInput();
                AllocationResult result = await Task.Run(() => AllocationEngine.Allocate(input, project.Rules, random, pinned));

                _session.Update(current => current with { Result = ProjectResult.From(result, seed, pinned) });
                if (!UseFixedSeed)
                {
                    _followingCount = true; // a seed that is off follows the last run, so switching it on repeats that
                    FixedSeed = seed;
                    _followingCount = false;
                }
                ShowResult(keepView: true, freshRun: true);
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

        // error-button: a click brings the allocate-button back
        [RelayCommand]
        private void DismissError()
        {
            State = RunState.Idle;
            ErrorMessage = string.Empty;
        }


        // === Result step ===

        public ResultViewModel Result { get; } = new();

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasNoResult))]
        [NotifyCanExecuteChangedFor(nameof(ExportWorkbookCommand), nameof(ExportCsvCommand))]
        public partial bool HasResult { get; set; }

        public bool HasNoResult => !HasResult;

        // shows the result over the data as it stands, grouped by the attribute the export groups by,
        // or by the option column picked for this session
        private void ShowResult(bool keepView = false, bool freshRun = false)
        {
            Project? project = _session.Project;
            ExportMessage = string.Empty;
            bool loading = _loading;
            _loading = true;
            Result.Show(project, keepView, freshRun);
            Result.ParticipantTable.GroupColumn = Result.GroupColumns.FirstOrDefault(column => column.Header == (_optionGroup ?? project?.GroupAttribute));
            _loading = loading;
            HasResult = Result.HasResult;
        }

        // the result was grouped by another column:
        // - an attribute, or none: the export groups by it too, so it is saved with the project
        // - an option column: kept for this session only, and the export keeps its attribute
        //   (its options sheet lists every option already)
        private void SaveGroup()
        {
            if (_loading || _session.Project is not Project project) return;

            TableColumn? group = Result.ParticipantTable.GroupColumn;
            _optionGroup = Result.IsOptionColumn(group) ? group!.Header : null;
            if (_optionGroup != null) return;
            string? attribute = group?.Header;
            if (attribute != project.GroupAttribute) Save(current => current with { GroupAttribute = attribute });
        }

        // --- options set by hand ---
        // one option cell of a participant in the result was typed or picked: the option is saved as set by hand;
        // a cell left as it was, or an option the participant has in another place, puts the cell back
        private void SetOption(int participant, int place, int? option)
        {
            ProjectResult? saved = _session.Project?.Result;
            if (saved == null) return;
            List<int> current = [.. saved.Current(participant)];
            bool unchanged = place < current.Count ? current[place] == option : option == null;
            bool twice = option is int id && current.Where((_, index) => index != place).Contains(id);
            if (unchanged || twice)
            {
                ShowResult(keepView: true);
                return;
            }
            if (place < current.Count)
            {
                if (option is int given) current[place] = given;
                else current.RemoveAt(place);
            }
            else if (option is int added) current.Add(added);
            Try(() => _session.Update(project => project with { Result = project.Result!.WithHand(new Dictionary<int, IReadOnlyList<int>> { [participant] = current }) }));
            ShowResult(keepView: true);
        }

        // --- export ---
        // the message of the notice bar of an export: where the result was saved, or why it was not
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasExportMessage))]
        public partial string ExportMessage { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool ExportFailed { get; set; }

        public bool HasExportMessage => ExportMessage.Length > 0;

        // "Workbook" of the "Export" menu
        [RelayCommand(CanExecute = nameof(HasResult))]
        private Task ExportWorkbookAsync() => ExportAsync(FileKind.Workbook);

        // "CSV files" of the "Export" menu
        [RelayCommand(CanExecute = nameof(HasResult))]
        private Task ExportCsvAsync() => ExportAsync(FileKind.Csv);

        // asks where to save and writes the result there as a workbook or as csv files;
        // the name suggested is that of the project file with "result" after it
        private async Task ExportAsync(FileKind kind)
        {
            Project? project = _session.Project;
            if (project?.Result == null) return;

            string? path = await _fileDialogs.PickToSaveAsync(kind, $"{_session.Name} result");
            if (path == null) return;

            // the run again with its seed, which carries the record of its draws, as long as it comes out as stored;
            // the options set by hand over it
            AllocationInput input = project.Data.ToInput();
            AllocationResult drawn = AllocationExplanation.Reproduce(input, project.Rules, project.Result) ?? project.Result.Drawn(input);
            AllocationResult result = project.Result.WithHandOver(drawn, input, project.Rules.OptionsPerParticipant);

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


        // === loading ===

        // the session opened a project: everything again from the project, on the step and with the tables as last looked at
        private void Load()
        {
            _loading = true;
            Project? project = _session.Project;
            Name = project != null ? _session.Name : string.Empty;

            LoadRules(project);
            OptionTable.Load(project);
            ParticipantTable.Load(project);
            ParticipantTable.SetOptions(OptionTable.Options);
            State = RunState.Idle;
            ErrorMessage = string.Empty;
            ExportMessage = string.Empty;
            SelectedTabIndex = 0;
            ShowResult();
            UpdateHistory();
            ApplyView();
            _loading = false;
        }

        // an undo or a redo: the project again, on the step that is open, with the search, sort and filters kept
        private void Revert()
        {
            _loading = true;
            Project? project = _session.Project;
            LoadRules(project);
            OptionTable.Load(project, keepView: true);
            ParticipantTable.Load(project, keepView: true);
            ParticipantTable.SetOptions(OptionTable.Options);
            ShowResult(keepView: true);
            _loading = false;
        }

        // fills the settings of the Lottery step from the rules of the project
        private void LoadRules(Project? project)
        {
            if (project == null) return;

            PriorityCount = project.Rules.PriorityCount;
            CountedWishes = project.Rules.WishesThatCount;
            OptionsPerParticipant = project.Rules.OptionsPerParticipant;
            ProcedureIndex = project.Rules.Procedure == AllocationProcedure.RankByRank ? 1 : 0;
            FillFreeSeats = project.Rules.FillFreeSeats;
            // the seed box shows a seed also while its switch is off: the fixed one, else the one of the last run, else a fresh one
            FixedSeed = project.FixedSeed ?? project.Result?.Seed ?? _newSeed();
            UseFixedSeed = project.FixedSeed != null;
        }

        // the session changed: the undo-button and the redo-button follow what it can undo and redo
        private void UpdateHistory()
        {
            CanUndo = _session.CanUndo;
            CanRedo = _session.CanRedo;
        }


        // === view ===

        // the tables whose view is kept, by the name it is kept under
        private (string Name, TableModel Table)[] ViewTables => new[]
        {
            ("participants", ParticipantTable.Table),
            ("options", OptionTable.Table),
            ("result participants", Result.ParticipantTable),
            ("result options", Result.OptionTable)
        };

        // shows the project as it was last looked at: its step, the view of the result and its tables;
        // the grouping of the result is a setting of the project, so it stays as the project says
        private void ApplyView()
        {
            _viewPath = _session.FilePath;
            if (_views == null || _viewPath == null || _views.ViewOf(_viewPath) is not ProjectViewData view) return;

            foreach ((string name, TableModel table) in ViewTables)
            {
                if (view.Tables.TryGetValue(name, out TableViewData? tableView)) table.ApplyView(tableView, withGroup: table != Result.ParticipantTable);
            }
            if (Enum.TryParse(view.ResultView, out ResultView resultView)) Result.View = resultView;
            SelectedTabIndex = Math.Clamp(view.Step, 0, ResultTab);
        }

        // keeps how the project is looked at, under the path of its file
        private void SaveView()
        {
            if (_loading || _views == null || _viewPath == null) return;

            _views.SaveView(new ProjectViewData
            {
                Path = _viewPath,
                Step = SelectedTabIndex,
                ResultView = Result.View.ToString(),
                Tables = ViewTables.ToDictionary(part => part.Name, part => part.Table.CaptureView())
            });
        }

        // the project file was renamed: its view moves to the new path
        private void MoveView()
        {
            if (_session.FilePath is not string path) return;
            if (_views != null && _viewPath != null) _views.MoveView(_viewPath, path);
            _viewPath = path;
        }


        // === saving ===

        // puts a count on a whole number from 0, then saves the rules:
        // 2.4           → 2
        // -1            → 0
        // an empty box  → 0
        private void Whole(double value, Action<double> set)
        {
            double whole = double.IsNaN(value) || value < 0 ? 0 : Math.Round(value);
            if (whole != value) set(whole); // comes back through here once whole
            else SaveRules();
        }

        // saves the settings of the Lottery step as the rules of the project; nothing while they are loaded
        private void SaveRules()
        {
            if (_loading) return;

            var rules = new AllocationRules
            {
                PriorityCount = (int)PriorityCount,
                CountedWishes = CountedWishes >= PriorityCount ? null : (int)CountedWishes,
                OptionsPerParticipant = (int)OptionsPerParticipant,
                Procedure = Procedure,
                FillFreeSeats = FillFreeSeats
            };
            Save(project => project with { Rules = rules });
            ShowResult(keepView: true); // the ranks of the granted wishes follow the priority count

            // the participants show as many priority columns as the count asks for
            Project? saved = _session.Project;
            if (saved != null && ParticipantTable.PriorityColumnCount != ParticipantTableViewModel.PriorityColumnsFor(saved)) ParticipantTable.Load(saved, keepView: true);
        }

        // saves the tables as they stand, after every edit of the user
        private void SaveTables()
        {
            var data = new ProjectData(ParticipantTable.AttributeNames, ParticipantTable.Entries(), OptionTable.Entries());
            Save(project => project.WithData(data));
            ShowResult(keepView: true);
        }

        private void Save(Func<Project, Project> change) => Try(() => _session.Update(change));

        // a save that fails shows its error in the error-button of the Lottery step; the change is kept in memory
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

        // shows message in the error-button
        private void Fail(string message)
        {
            ErrorMessage = message;
            State = RunState.Failed;
        }
    }
}
