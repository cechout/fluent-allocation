using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using FluentAllocation.ViewModels.Table;

namespace FluentAllocation.ViewModels
{
    // the two views of the Result step, as the view switch has them
    public enum ResultView
    {
        Participants, // where everyone landed
        Options // how every option filled
    }

    // one part of a choice bar: its name, how many places it holds, and its kind
    //
    // kind:
    // - 0 and up: the rank of the wish the places were granted for, from 0
    // - below 0: one of the constants, e.g. FreeSeat, or NotAllocated for the empty rest
    public sealed record ChoicePart(string Label, int Count, int Kind)
    {
        public const int FreeSeat = -1; // a seat drawn for someone whose wishes were all full
        public const int NotAllocated = -2; // the places nobody got; the empty rest of the bar
        public const int Missing = -3; // seats needed past the seats there are
        public const int Covered = -4; // seats needed that there are seats for
        public const int ByHand = -5; // an option set by hand, wished for or not
    }

    // one of the value tiles: its name, the value, and its unit in secondary text
    // (Enough colors the value green or red; null leaves it plain)
    public sealed record ResultTile(string Label, string Value, string Unit, bool? Enough = null);

    // one ticked row in the details pane: its name, its meta line and a line per reason box
    // - a participant: why they got what they got, a line per wish
    //   meta → "Id 3 · lottery number 7 · 1/1"
    // - an option: who got it, a line per participant
    //   meta → "Id 2 · 3/3"
    public sealed record ParticipantReasons(string Name, string Meta, IReadOnlyList<ReasonLine> Lines);

    // the view model of the Result step:
    // all of it worked out from the last run over the data as it is now
    // - value tiles and choice bar: the facts of the run, over everything
    // - table: the participants or the options, as the view switch says; only looked at, but for the options of a
    //   participant, which are set by hand there
    // - details pane: why every ticked participant got what they got, or who got every ticked option
    // - foot: how the run drew, its seed to copy, the rows with a problem to tick
    // - notice bar: the data changed after the run
    public partial class ResultViewModel : ObservableObject
    {
        // === constants and fields ===

        // --- cells of a row ---
        private const int IdCell = 0;
        private const int NameCell = 1;
        private const int AttributeCells = 2; // the attributes follow the name

        // --- the run shown ---
        private int _attributeCount;
        private int _allocatedCell; // the first option cell of a participant row
        private int _slots; // the option cells of a participant row, one per option they need
        private bool _showing; // while the rows are filled, an option cell that changes is no edit
        private Dictionary<string, int> _optionIds = new(StringComparer.CurrentCultureIgnoreCase); // the Id of every option by its name
        private ProjectResult? _saved; // the last run as the project keeps it; null without one

        // --- lead glyph of an option cell and a reason box ---
        public const string PencilGlyph = "\uE70F"; // before an option set by hand
        public const string FreeSeatGlyph = "\uE8FB"; // before an option drawn as a free seat, the glyph of its setting


        // === constructor ===

        public ResultViewModel()
        {
            ParticipantTable = new TableModel("participant", "participants", () => new TableRow(Array.Empty<string>())) { IsReadOnly = true };
            OptionTable = new TableModel("option", "options", () => new TableRow(Array.Empty<string>())) { IsReadOnly = true };
            OptionTable.SetColumns(new TableColumn[]
            {
                new TableColumn("Id", 0, 0.6, isNumber: true, fitsContent: true),
                new TableColumn("Name", 1, 2, startsGroup: true),
                new TableColumn("Capacity", 2, 1, isNumber: true),
                new TableColumn("Filled", 3, 3, startsGroup: true),
                new TableColumn("Free", 4, 1, isNumber: true)
            });

            // a tick in either table fills the details pane again
            ParticipantTable.TicksChanged += UpdateReasons;
            OptionTable.TicksChanged += UpdateReasons;
        }


        // === parts of the Result step ===

        // --- table ---

        public TableModel ParticipantTable { get; } // where everyone landed, grouped by an attribute or not

        // the columns the participants may be grouped by: the attributes and the option columns
        public IEnumerable<TableColumn> GroupColumns => ParticipantTable.Columns.Where(column => column.CellIndex >= AttributeCells && column.CellIndex < AttributeCells + _attributeCount + _slots);

        // an option column of the participants
        // (the export already lists every option on a worksheet of its own)
        public bool IsOptionColumn(TableColumn? column) => column != null && column.CellIndex >= _allocatedCell && column.CellIndex < _allocatedCell + _slots;

        public TableModel OptionTable { get; } // how every option filled, its seats split by the choice they went to

        // --- result hint and view switch ---

        // the project has a run to show; the result hint stands in its place otherwise
        [ObservableProperty]
        public partial bool HasResult { get; private set; }

        // the view the view switch is on
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsParticipantView), nameof(IsOptionView))]
        public partial ResultView View { get; set; }

        public bool IsParticipantView => View == ResultView.Participants;

        public bool IsOptionView => View == ResultView.Options;

        // the view switch moved: the details pane shows the ticked rows of the table of that view
        partial void OnViewChanged(ResultView value) => UpdateReasons();


        // --- value tiles and choice bar ---

        [ObservableProperty]
        public partial IReadOnlyList<ResultTile> Tiles { get; private set; } = [];

        // the parts of the choice bar:
        // the places granted by the choice they went to, the free seats, those set by hand and the places nobody got,
        // in that order
        [ObservableProperty]
        public partial IReadOnlyList<ChoicePart> Choices { get; private set; } = [];

        // the total of the choice bar:
        // everyone needs one option       → "10 participants"
        // everyone needs several, e.g. 2  → "20 places"
        [ObservableProperty]
        public partial string ChoicesTotalText { get; private set; } = string.Empty;

        // --- foot: how the run drew ---

        // a lottery that kept its seed → "Lottery number, seed 48213"
        // rank by rank without a seed  → "Rank by rank"
        [ObservableProperty]
        public partial string RunText { get; private set; } = string.Empty;

        // --- notice bar ---

        // the participants or the options were edited after the run
        [ObservableProperty]
        public partial bool DataChanged { get; private set; }

        // --- details pane ---

        // the details pane, shown or not, as the details-toggle says:
        // the reasons of the ticked participants, or who got the ticked options
        [ObservableProperty]
        public partial bool ShowsReasons { get; set; } = true;

        // the details of the ticked rows of the table shown, in its order
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasNoReasons))]
        public partial IReadOnlyList<ParticipantReasons> Reasons { get; private set; } = [];

        public bool HasNoReasons => Reasons.Count == 0;

        // why there are no reasons although rows are ticked: the run does not come back from its seed
        [ObservableProperty]
        public partial string ReasonsUnknownText { get; private set; } = string.Empty;

        // what the empty details pane says
        public string ReasonsHint => IsOptionView ? "Tick options to see who got them."
            : ReasonsUnknownText.Length > 0 ? ReasonsUnknownText : "Tick participants to see why they got what they got.";

        // the details of every row, by its Id
        private readonly Dictionary<int, ParticipantReasons> _reasons = []; // why every participant of the run got what they got
        private readonly Dictionary<int, ParticipantReasons> _takers = []; // who got every option

        // --- foot: copy-seed-button ---

        // the seed of the run, to copy; empty without one
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasSeed))]
        public partial string SeedText { get; private set; } = string.Empty;

        public bool HasSeed => SeedText.Length > 0;

        // --- foot: select-problems-button ---

        // a row of either table has a problem (see SelectProblems)
        [ObservableProperty]
        public partial bool HasProblems { get; private set; }

        private HashSet<int> _shortIds = []; // the Ids of the participants with a problem

        // ticks the rows with a problem, and only them: the participants who got fewer options than they need or an
        // option set by hand they never wished for, and in the options view the options past their capacity
        public void SelectProblems()
        {
            if (IsOptionView) OptionTable.SetChecked(OptionTable.Rows.Select(row => (row, _crowdedIds.Contains(IdOf(row)))));
            else ParticipantTable.SetChecked(ParticipantTable.Rows.Select(row => (row, _shortIds.Contains(IdOf(row)))));
        }

        private HashSet<int> _crowdedIds = []; // the Ids of the options past their capacity

        // --- editor of an option cell ---

        // an option cell of a participant changed in its editor: the participant, the place of the option among
        // theirs, and the option, null for none
        public event Action<int, int, int?>? OptionEdited;

        // every option with its seats taken, for the editor of an option cell
        private IReadOnlyList<(int Id, string Name, int Capacity)> _options = [];
        private Dictionary<int, int> _taken = [];


        // === showing ===

        // shows the last run of the project over its data as it is now; everything empties without a project or a run
        // - keepView: leaves the search, the sort and the filters of both tables as they are, and the ticks
        // - freshRun, or no keepView: ticks the participants with a problem instead
        public void Show(Project? project, bool keepView = false, bool freshRun = false)
        {
            ProjectResult? saved = project?.Result;
            _saved = saved;
            HasResult = saved != null;
            DataChanged = saved?.DataChanged == true;
            if (project == null || saved == null)
            {
                _reasons.Clear();
                _takers.Clear();
                ReasonsUnknownText = string.Empty;
                ParticipantTable.SetRows([]);
                OptionTable.SetRows([]);
                Tiles = [];
                Choices = [];
                ChoicesTotalText = RunText = SeedText = string.Empty;
                _shortIds = [];
                _crowdedIds = [];
                _options = [];
                _taken = [];
                HasProblems = false;
                return;
            }

            AllocationInput input = project.Data.ToInput();
            AllocationResult result = saved.For(input, project.Rules.OptionsPerParticipant);
            int priorities = project.Rules.WishesThatCount;
            int needed = project.Rules.OptionsPerParticipant;

            _optionIds = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
            foreach (Option option in input.Options) _optionIds.TryAdd(option.Name.Text.Trim(), option.Id);

            // ByHand for an option set by hand, also one that was wished, as its cell says; else the rank it was
            // wished at, and FreeSeat outside the counted wishes
            int KindOf(Participant participant, Option option)
            {
                if (saved.SetByHand(participant.Id).Contains(option.Id)) return ChoicePart.ByHand;
                int rank = participant.Priorities.Take(priorities).ToList().IndexOf(option.Id);
                return rank >= 0 ? rank : ChoicePart.FreeSeat;
            }

            AllocationResult? run = AllocationExplanation.Reproduce(input, project.Rules, saved);
            _showing = true;
            try
            {
                ShowParticipants(project, input, result, run, saved.Seed != null, KindOf, keepView, freshRun || !keepView);
                ShowOptions(input, result, KindOf, keepView);
            }
            finally
            {
                _showing = false;
            }
            ShowFacts(input, result, KindOf, needed, saved);

            string procedure = result.LotteryNumbers != null ? "Lottery number" : "Rank by rank";
            RunText = saved.Seed is int seed ? $"{procedure}, seed {seed.ToString(CultureInfo.CurrentCulture)}" : procedure;
            SeedText = saved.Seed is int copied ? copied.ToString(CultureInfo.InvariantCulture) : string.Empty;
        }

        // fills the participants table, and the reasons of every participant for the details pane
        // - run: the run again with its seed, which tells why; null when it does not come out as stored
        // - seeded: the run kept its seed
        // - tickShort: ticks the participants with a problem
        private void ShowParticipants(Project project, AllocationInput input, AllocationResult result, AllocationResult? run, bool seeded, Func<Participant, Option, int> kindOf, bool keepView, bool tickShort)
        {
            IReadOnlyList<string> attributes = project.Data.AttributeNames;
            bool numbered = result.LotteryNumbers != null;
            int allocatedCell = AttributeCells + attributes.Count;
            _attributeCount = attributes.Count;

            var columns = new List<TableColumn>
            {
                new TableColumn("Id", IdCell, 0.6, isNumber: true, fitsContent: true),
                new TableColumn("Name", NameCell, 2, startsGroup: true)
            };
            columns.AddRange(attributes.Select((name, index) => new TableColumn(name, AttributeCells + index, 1)));
            // one option cell per option a participant needs (or got, past a changed setting), picked in place from
            // the options
            int needed = project.Rules.OptionsPerParticipant;
            int slots = Math.Max(1, Math.Max(needed, result.Assignments.Values.Select(given => given.Count).DefaultIfEmpty(0).Max()));
            _allocatedCell = allocatedCell;
            _slots = slots;
            List<string> optionNames = [.. input.Options.Select(option => option.Name.Text)];
            for (int slot = 0; slot < slots; slot++)
            {
                string header = slots == 1 ? "Allocated" : $"Allocated {(slot + 1).ToString(CultureInfo.CurrentCulture)}";
                int place = slot;
                columns.Add(new TableColumn(header, allocatedCell + slot, 2, TableColumnKind.Choice, optionNames, startsGroup: slot == 0) { IsEditable = true, ChoicesFor = row => ChoicesOf(IdOf(row), place) });
            }
            int choiceCell = allocatedCell + slots;
            columns.Add(new TableColumn("Choice", choiceCell, 1));
            if (numbered) columns.Add(new TableColumn("Lottery number", choiceCell + 1, 1, isNumber: true, startsGroup: true));
            ParticipantTable.SetColumns(columns);

            // why every participant got what they got, for the details pane;
            // nothing when the run does not come back from its seed
            Dictionary<int, Option> optionsById = input.Options.ToDictionary(option => option.Id);
            _reasons.Clear();
            if (run != null)
            {
                foreach (Participant again in run.Assignments.Keys)
                {
                    List<string> meta = [$"Id {again.Id.ToString(CultureInfo.CurrentCulture)}"];
                    if (run.LotteryNumbers != null && run.LotteryNumbers.TryGetValue(again, out int drawn)) meta.Add($"lottery number {drawn.ToString(CultureInfo.CurrentCulture)}");
                    int now = project.Result!.Current(again.Id).Count;
                    meta.Add(project.Result.SetByHand(again.Id).Count > 0
                        ? $"{now.ToString(CultureInfo.CurrentCulture)}/{Math.Max(needed, now).ToString(CultureInfo.CurrentCulture)}"
                        : AllocationExplanation.Summary(again, run, needed));
                    // the wishes, then every free seat still held, then every option set by hand
                    IEnumerable<ReasonLine> freeSeats = project.Result.Current(again.Id).Where(optionsById.ContainsKey)
                        .Where(id => !project.Result.SetByHand(again.Id).Contains(id) && !again.Priorities.Take(project.Rules.WishesThatCount).Contains(id))
                        .Select(id => new ReasonLine("Free seat", optionsById[id].Name.Text, string.Empty, optionsById[id].Name.Text, ReasonKind.FreeSeat));
                    IEnumerable<ReasonLine> byHand = project.Result.SetByHand(again.Id).Where(optionsById.ContainsKey)
                        .Select(id => new ReasonLine("Set by hand", optionsById[id].Name.Text, string.Empty, optionsById[id].Name.Text, ReasonKind.ByHand));
                    _reasons[again.Id] = new ParticipantReasons(again.Name.Text, string.Join(" \u00B7 ", meta), [.. AllocationExplanation.Lines(again, project.Rules, run, optionsById), .. freeSeats, .. byHand]);
                }
            }
            ReasonsUnknownText = run != null ? string.Empty : seeded
                ? "The data or the settings changed since the run, so its draws can no longer be retraced. Allocate again to see why."
                : "This result was made before the draws were kept. Allocate again to see why.";
            HashSet<int> ticked = keepView ? [.. ParticipantTable.Rows.Where(row => row.IsChecked).Select(IdOf)] : [];

            HashSet<Participant> shortOfPlaces = [.. result.Unallocated];
            HashSet<int> unwished = [];
            ProjectResult saved = project.Result!;
            IEnumerable<TableRow> rows = input.Participants.Select(participant =>
            {
                IReadOnlyList<Option> given = result.Assignments[participant];
                IReadOnlyList<int> byHand = saved.SetByHand(participant.Id);
                var cells = new List<TableCell>
                {
                    new(participant.Id.ToString(CultureInfo.CurrentCulture)),
                    new(participant.Name.Text, participant.Name)
                };
                cells.AddRange(attributes.Select(name => participant.Attributes.TryGetValue(name, out SheetValue? value) ? new TableCell(value.Text, value) : new TableCell(string.Empty)));

                // one cell per option:
                // - set by hand: the pencil and the by hand fill (ticked as a problem where it was never wished)
                // - drawn as a free seat: the glyph of the free seats setting and the free seat fill
                // - the first empty one: the places still missing
                for (int slot = 0; slot < slots; slot++)
                {
                    Option? option = slot < given.Count ? given[slot] : null;
                    var cell = new TableCell(option?.Name.Text ?? string.Empty);
                    if (option != null && byHand.Contains(option.Id))
                    {
                        cell.Glyph = PencilGlyph;
                        if (!participant.Priorities.Contains(option.Id))
                        {
                            cell.Mark(CellSeverity.Marked, "Set by hand; not among the wishes");
                            unwished.Add(participant.Id);
                        }
                        else cell.Mark(CellSeverity.Marked, "Set by hand");
                    }
                    else if (option != null && kindOf(participant, option) == ChoicePart.FreeSeat)
                    {
                        cell.Glyph = FreeSeatGlyph;
                        cell.Mark(CellSeverity.Drawn, "Free seat");
                    }
                    if (option == null && slot == given.Count && shortOfPlaces.Contains(participant))
                    {
                        cell.Mark(CellSeverity.Warning, given.Count == 0 ? "Got nothing" : $"Got {given.Count} of {needed}");
                    }
                    int participantId = participant.Id, place = slot;
                    cell.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(TableCell.Text)) CellEdited(participantId, place, cell.Text);
                    };
                    cells.Add(cell);
                }
                cells.Add(new TableCell(string.Join(", ", given.Select(option => byHand.Contains(option.Id) ? "By hand" : ChoiceText(kindOf(participant, option))))));
                if (numbered)
                {
                    cells.Add(new TableCell(result.LotteryNumbers!.TryGetValue(participant, out int number) ? number.ToString(CultureInfo.CurrentCulture) : string.Empty));
                }
                return new TableRow(cells);
            });

            if (keepView) ParticipantTable.ReplaceRows(rows);
            else ParticipantTable.SetRows(rows);

            // the rows ticked before an edit stay ticked;
            // a fresh result ticks those who got less than they need, so their reasons show at once
            _shortIds = [.. result.Unallocated.Select(participant => participant.Id).Concat(unwished)];
            if (tickShort) ticked = [.. _shortIds];
            if (ticked.Count > 0) ParticipantTable.SetChecked(ParticipantTable.Rows.Where(row => ticked.Contains(IdOf(row))).Select(row => (row, true)));
            UpdateReasons();
        }

        // fills the options table, and who got every option for the details pane
        private void ShowOptions(AllocationInput input, AllocationResult result, Func<Participant, Option, int> kindOf, bool keepView)
        {
            // the kinds of the seats of every option
            Dictionary<Option, List<int>> seats = input.Options.ToDictionary(option => option, _ => new List<int>());
            foreach ((Participant participant, IReadOnlyList<Option> given) in result.Assignments)
            {
                foreach (Option option in given) seats[option].Add(kindOf(participant, option));
            }

            // the text of a bar cell, the seats taken against the capacity → "3 / 5"
            string Filled(Option option) => $"{seats[option].Count.ToString(CultureInfo.CurrentCulture)} / {option.Capacity.ToString(CultureInfo.CurrentCulture)}";
            _crowdedIds = [.. input.Options.Where(option => seats[option].Count > Math.Max(0, option.Capacity)).Select(option => option.Id)];
            _options = [.. input.Options.Select(option => (option.Id, option.Name.Text, Math.Max(0, option.Capacity)))];
            _taken = input.Options.ToDictionary(option => option.Id, option => seats[option].Count);

            // who got every option, in the colors of the choice it was for them: by their wish, then the free seats (the
            // free seat fill and its glyph), then those set by hand (the by hand fill and the pencil)
            _takers.Clear();
            foreach (Option option in input.Options)
            {
                List<(int Order, int Kind, ReasonLine Line)> takers = [];
                foreach ((Participant participant, IReadOnlyList<Option> given) in result.Assignments)
                {
                    if (!given.Contains(option)) continue;
                    if (_saved?.SetByHand(participant.Id).Contains(option.Id) == true)
                    {
                        takers.Add((2, 0, new ReasonLine(participant.Name.Text, "set by hand", string.Empty, participant.Name.Text, ReasonKind.ByHand)));
                        continue;
                    }
                    int kind = kindOf(participant, option);
                    if (kind == ChoicePart.FreeSeat)
                    {
                        takers.Add((1, kind, new ReasonLine(participant.Name.Text, "free seat", string.Empty, participant.Name.Text, ReasonKind.FreeSeat)));
                        continue;
                    }
                    string number = kind >= 0 ? (kind + 1).ToString(CultureInfo.CurrentCulture) : string.Empty;
                    takers.Add((kind >= 0 ? 0 : 1, kind, new ReasonLine(participant.Name.Text, ChoiceText(kind), number, participant.Name.Text, ReasonKind.Chosen, kind)));
                }
                List<ReasonLine> lines = [.. takers.OrderBy(taker => taker.Order).ThenBy(taker => taker.Kind).Select(taker => taker.Line)];
                string meta = $"Id {option.Id.ToString(CultureInfo.CurrentCulture)} \u00B7 {seats[option].Count.ToString(CultureInfo.CurrentCulture)}/{Math.Max(0, option.Capacity).ToString(CultureInfo.CurrentCulture)}";
                _takers[option.Id] = new ParticipantReasons(option.Name.Text, meta, lines);
            }
            int largest = input.Options.Select(option => option.Capacity).DefaultIfEmpty(0).Max();
            string widest = input.Options.Select(Filled).OrderByDescending(text => text.Length).FirstOrDefault() ?? string.Empty;

            // every bar as long as its capacity against the largest one, so the bars compare;
            // seats set by hand past the capacity are a second bar, and a critical fill on what is free
            IEnumerable<TableRow> rows = input.Options.Select(option =>
            {
                List<int> kinds = seats[option];
                int capacity = Math.Max(0, option.Capacity);
                double share = largest > 0 ? (double)option.Capacity / largest : 0;
                var bar = new BarCell(Filled(option), Parts([.. kinds.Take(capacity)], capacity - Math.Min(capacity, kinds.Count), "Empty"), share, widest);
                if (kinds.Count > capacity) bar.Overflow = [.. Parts([.. kinds.Skip(capacity)], 0, "Empty").Where(part => part.Count > 0)];
                var free = new TableCell((capacity - kinds.Count).ToString(CultureInfo.CurrentCulture));
                if (kinds.Count > capacity) free.Mark(CellSeverity.Error, $"{kinds.Count - capacity} past the capacity");
                return new TableRow(new TableCell[]
                {
                    new(option.Id.ToString(CultureInfo.CurrentCulture)),
                    new(option.Name.Text, option.Name),
                    new(option.Capacity.ToString(CultureInfo.CurrentCulture)),
                    bar,
                    free
                });
            });

            if (keepView) OptionTable.ReplaceRows(rows);
            else OptionTable.SetRows(rows);
            HasProblems = _shortIds.Count > 0 || _crowdedIds.Count > 0;
        }

        // the list of the choice editor for the option cell of a participant at a place:
        // every option with how full it is ("3 / 5")
        // - an option that is full, or that the participant holds at another place: listed, but cannot be picked
        // - the option of the cell: can always be picked
        private IReadOnlyList<TableChoice> ChoicesOf(int participant, int slot)
        {
            IReadOnlyList<int> held = _saved?.Current(participant) ?? [];
            int? own = slot < held.Count ? held[slot] : null;
            return [.. _options.Select(option =>
            {
                int taken = _taken.GetValueOrDefault(option.Id);
                string detail = $"{taken.ToString(CultureInfo.CurrentCulture)} / {option.Capacity.ToString(CultureInfo.CurrentCulture)}";
                return new TableChoice(option.Name, detail, CanTake(option.Id, own, held));
            })];
        }

        // whether a participant who holds held can take option in the cell that has own;
        // own always, any other only while it has a seat left and the participant does not hold it
        private bool CanTake(int option, int? own, IReadOnlyList<int> held)
        {
            if (option == own) return true;
            int capacity = _options.FirstOrDefault(entry => entry.Id == option).Capacity;
            return !held.Contains(option) && _taken.GetValueOrDefault(option) < capacity;
        }

        // a name typed or picked in an option cell:
        // - an empty cell: drops that option
        // - an option that can be taken there: takes it
        // - a name that is no option, or an option that cannot be taken there: puts the one the cell had back
        // (no edit while the rows are filled)
        private void CellEdited(int participant, int slot, string text)
        {
            if (_showing) return;
            IReadOnlyList<int> held = _saved?.Current(participant) ?? [];
            int? own = slot < held.Count ? held[slot] : null;
            string name = text.Trim();
            if (name.Length == 0) OptionEdited?.Invoke(participant, slot, null);
            else if (_optionIds.TryGetValue(name, out int id) && CanTake(id, own, held)) OptionEdited?.Invoke(participant, slot, id);
            else OptionEdited?.Invoke(participant, slot, own);
        }

        // fills the value tiles and the choice bar
        private void ShowFacts(AllocationInput input, AllocationResult result, Func<Participant, Option, int> kindOf, int needed, ProjectResult saved)
        {
            List<int> kinds = [.. result.Assignments.SelectMany(pair => pair.Value.Select(option => kindOf(pair.Key, option)))];

            // every participant wants as many places as the rules say, or the more they got before the rules changed
            int wanted = result.Assignments.Sum(pair => Math.Max(needed, pair.Value.Count));
            int participants = input.Participants.Count;
            int complete = participants - result.Unallocated.Count;
            int capacity = input.Options.Sum(option => Math.Max(0, option.Capacity));
            int firstGranted = result.Assignments.Count(pair => pair.Value.Any(option => kindOf(pair.Key, option) == 0)); // participants

            Choices = Parts(kinds, wanted - kinds.Count, "Not allocated");
            ChoicesTotalText = needed > 1 ? Count(wanted, "place") : Count(participants, "participant");

            // the seats left per option, so one filled past its capacity by hand takes none from the others
            int freeSeats = input.Options.Sum(option => Math.Max(0, Math.Max(0, option.Capacity) - result.Assignments.Values.Count(given => given.Contains(option))));

            // the value tiles: counted in participants, but for the seats;
            // the two that split the participants side by side;
            // "Changed by hand" only while a participant has an option set by hand
            var tiles = new List<ResultTile>
            {
                new ResultTile("Fully allocated", Number(complete), $"of {Number(participants)}"),
                new ResultTile("Not fully allocated", Number(result.Unallocated.Count), $"of {Number(participants)}"),
                new ResultTile("First choice granted", Number(firstGranted), $"of {Number(participants)}"),
                new ResultTile("Free seats", Number(freeSeats), $"of {Number(capacity)}")
            };
            int changed = input.Participants.Count(participant => saved.SetByHand(participant.Id).Count > 0);
            if (changed > 0) tiles.Add(new ResultTile("Changed by hand", Number(changed), $"of {Number(participants)}"));
            Tiles = tiles;
        }


        // === private helpers ===

        // fills the details pane: the details of the ticked rows of the table shown, in its order
        private void UpdateReasons()
        {
            (TableModel table, Dictionary<int, ParticipantReasons> details) = IsOptionView ? (OptionTable, _takers) : (ParticipantTable, _reasons);
            Reasons = [.. table.Rows.Where(row => row.IsChecked).Select(row => details.GetValueOrDefault(IdOf(row))).OfType<ParticipantReasons>()];
            OnPropertyChanged(nameof(ReasonsHint));
        }

        // the Id of a row; -1 where its Id cell holds no number
        private static int IdOf(TableRow row) => int.TryParse(row.Cells[IdCell].Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int id) ? id : -1;

        // the parts of a bar, from the kinds of its places:
        // 1. the choices from the first up to the last one granted
        // 2. the free seats, if any
        // 3. those set by hand, if any
        // 4. the rest, under its own name
        private static IReadOnlyList<ChoicePart> Parts(List<int> kinds, int rest, string restLabel)
        {
            int last = kinds.Where(kind => kind >= 0).DefaultIfEmpty(0).Max();
            var parts = new List<ChoicePart>();
            for (int rank = 0; rank <= last; rank++)
            {
                parts.Add(new ChoicePart($"{Ordinal(rank + 1)} choice", kinds.Count(kind => kind == rank), rank));
            }
            int free = kinds.Count(kind => kind == ChoicePart.FreeSeat);
            if (free > 0) parts.Add(new ChoicePart("Free seat", free, ChoicePart.FreeSeat));
            int byHand = kinds.Count(kind => kind == ChoicePart.ByHand);
            if (byHand > 0) parts.Add(new ChoicePart("By hand", byHand, ChoicePart.ByHand));
            parts.Add(new ChoicePart(restLabel, Math.Max(0, rest), ChoicePart.NotAllocated));
            return parts;
        }

        // the word for a kind in the "Choice" column and in a reason box:
        // 0        → "1st"
        // FreeSeat → "Free seat"
        // ByHand   → "By hand"
        public static string ChoiceText(int kind) => kind switch
        {
            ChoicePart.FreeSeat => "Free seat",
            ChoicePart.ByHand => "By hand",
            _ => Ordinal(kind + 1)
        };

        // 1st, 2nd, 3rd, 4th, 11th, 21st
        public static string Ordinal(int number) => AllocationExplanation.Ordinal(number);

        private static string Number(int value) => value.ToString(CultureInfo.CurrentCulture);

        // 1 "place"  → "1 place"
        // 20 "place" → "20 places"
        private static string Count(int count, string one) => count == 1 ? $"1 {one}" : $"{count.ToString(CultureInfo.CurrentCulture)} {one}s";
    }
}
