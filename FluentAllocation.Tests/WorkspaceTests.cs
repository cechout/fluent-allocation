using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.ViewModels;
using FluentAllocation.ViewModels.Table;
using Xunit;
using static FluentAllocation.Tests.Workbooks;

namespace FluentAllocation.Tests
{
    // the session, the start page, the import dialog and the project page together, without a window:
    // the pickers are a queue of answers, the files real ones in a temp folder
    public sealed class WorkspaceTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "FluentAllocation.Tests", Guid.NewGuid().ToString("N"));
        private readonly FakeDialogs _dialogs = new FakeDialogs();
        private readonly FakeRecent _recent = new FakeRecent();
        private readonly ProjectSession _session;
        private readonly StartViewModel _start;
        private readonly ProjectViewModel _project;

        public WorkspaceTests()
        {
            Directory.CreateDirectory(_folder);
            _session = new ProjectSession(_recent, () => new DateTime(2026, 12, 25, 10, 0, 0));
            _start = new StartViewModel(_session, _dialogs, _recent, () => new DateTime(2026, 12, 25, 12, 0, 0));
            _project = new ProjectViewModel(_session, _dialogs, () => 1);
        }

        public void Dispose()
        {
            try { Directory.Delete(_folder, true); }
            catch { /* a temp folder left behind costs nothing */ }
        }

        private string InFolder(string name) => Path.Combine(_folder, name);

        // Ada and Ben both want Art, which has one seat; nobody chose Music
        private string WriteSource()
        {
            string path = InFolder("staff.xlsx");
            using XLWorkbook workbook = Source(new[] { Row(1, "Ada", "North", 1), Row(2, "Ben", "South", 1) }, new[] { Row(1, "Art", 1), Row(2, "Music", 1) }, new[] { "Team" });
            workbook.SaveAs(path);
            return path;
        }

        // runs the import with the dialog confirmed, the workbook picked and the project saved to staff.allocation
        private async Task Import()
        {
            _start.ShowImport = async import =>
            {
                await import.PickWorkbookCommand.ExecuteAsync(null);
                return import.CanImport;
            };
            _dialogs.Answers.Enqueue(WriteSource());
            _dialogs.Answers.Enqueue(InFolder("staff.allocation"));
            await _start.ImportCommand.ExecuteAsync(null);
        }


        // === start page ===

        [Fact]
        public async Task ATemplateBecomesAProjectOfItsOwnAndStaysAsItWas()
        {
            Project template = Project.Empty with { Rules = new AllocationRules { PriorityCount = 2, OptionsPerParticipant = 1 } };
            var start = new StartViewModel(_session, _dialogs, _recent, templates: [new ProjectTemplate("Team day", template)]);
            Assert.Equal("Team day", start.Templates.Single().Name);
            Assert.Equal("0 participants · 0 options · 2 wishes", start.Templates.Single().Detail);

            _dialogs.Answers.Enqueue(InFolder("my day.allocation"));
            await start.CreateFromTemplateCommand.ExecuteAsync(start.Templates[0]);

            Assert.True(_session.IsOpen);
            Assert.Equal("my day", _session.Name);
            Assert.Equal("save Project Team day", _dialogs.Calls.Last());
            Assert.Equal(2, _project.PriorityCount);
            Assert.Same(template, start.Templates[0].Project);
        }

        [Fact]
        public async Task ATemplateCalledOffCreatesNothing()
        {
            var start = new StartViewModel(_session, _dialogs, _recent, templates: [new ProjectTemplate("Team day", Project.Empty)]);

            _dialogs.Answers.Enqueue(null);
            await start.CreateFromTemplateCommand.ExecuteAsync(start.Templates[0]);

            Assert.False(_session.IsOpen);
        }

        [Fact]
        public async Task AnImportCreatesTheProjectFileAndOpensIt()
        {
            await Import();

            Assert.True(_session.IsOpen);
            Assert.Equal("staff", _session.Name);
            Assert.True(File.Exists(InFolder("staff.allocation")));
            Assert.Equal("save Project staff", _dialogs.Calls.Last());
            Assert.Equal(new[] { "1", "Ada", "North", "Art" }, _project.ParticipantTable.Table.Rows[0].Cells.Select(cell => cell.Text));
            Assert.Equal(new[] { "Ada", "Ben" }, _project.ParticipantTable.Table.Rows.Select(row => row.Cells[1].Text));
            Assert.Equal(1, _project.PriorityCount);
            Assert.Equal(new[] { "staff" }, _start.RecentProjects.Select(item => item.Name));
            Assert.Equal("Today, " + new DateTime(2026, 12, 25, 10, 0, 0).ToString("t"), _start.RecentProjects[0].OpenedLabel);
        }

        [Fact]
        public async Task ACancelledSaveDialogOpensNothing()
        {
            _dialogs.Answers.Enqueue(null);
            await _start.NewProjectCommand.ExecuteAsync(null);

            Assert.False(_session.IsOpen);
        }

        [Fact]
        public async Task ANewProjectIsEmptyAndSavedAtOnce()
        {
            _dialogs.Answers.Enqueue(InFolder("empty.allocation"));
            await _start.NewProjectCommand.ExecuteAsync(null);

            Assert.True(File.Exists(InFolder("empty.allocation")));
            Assert.Empty(_project.ParticipantTable.Table.Rows);
            Assert.True(_project.ParticipantTable.Table.IsEmpty);
            Assert.Equal(new[] { "Id", "Name", "Priority 1", "Priority 2", "Priority 3" }, _project.ParticipantTable.Table.Columns.Select(column => column.Header));
            Assert.Empty(_project.OptionTable.Table.Rows);
        }

        [Fact]
        public void ARecentProjectThatIsGoneLeavesTheList()
        {
            _recent.AddRecent(InFolder("gone.allocation"), DateTime.Now);
            _start.RefreshRecent();

            _start.OpenRecentCommand.Execute(_start.RecentProjects[0]);

            Assert.Empty(_start.RecentProjects);
            Assert.True(_start.HasNoRecent);
            Assert.StartsWith("\"gone\" no longer exists", _start.ErrorMessage);
        }


        // === import dialog ===

        [Fact]
        public async Task TheImportDialogReadsAndPreviews()
        {
            using var import = new ImportViewModel(_dialogs);
            _dialogs.Answers.Enqueue(WriteSource());
            await import.PickWorkbookCommand.ExecuteAsync(null);

            Assert.True(import.CanImport);
            Assert.Equal(1, import.AttributeCount);
            Assert.Equal("2 participants, 2 options, 1 attribute and 1 priority", import.Summary);
            Assert.Equal("Id, Name, Team?, Priority 1", import.PreviewHeaders);
            Assert.Equal("1|Ada|North|1; 2|Ben|South|1", import.PreviewCells);
        }

        [Fact]
        public async Task ADroppedWorkbookIsFilledIntoTheImport()
        {
            _start.ShowImport = import => Task.FromResult(import.CanImport);
            _dialogs.Answers.Enqueue(InFolder("staff.allocation"));

            await _start.ImportFilesAsync([WriteSource()]);

            Assert.True(_session.IsOpen);
            Assert.Equal("staff", _session.Name);
            Assert.Equal("save Project staff", _dialogs.Calls.Single());
        }

        // the csv named for options holds the options, whichever comes first
        [Fact]
        public void DroppedCsvFilesFindTheirPlaces()
        {
            using var import = new ImportViewModel(_dialogs);

            import.Fill([InFolder("options.csv"), InFolder("people.csv")]);

            Assert.True(import.IsCsv);
            Assert.Equal(InFolder("people.csv"), import.ParticipantsCsvPath);
            Assert.Equal(InFolder("options.csv"), import.OptionsCsvPath);
        }

        // with no attribute column, Team is read as a priority, and a name is no option Id
        [Fact]
        public async Task AWrongAttributeCountShowsTheProblem()
        {
            using var import = new ImportViewModel(_dialogs);
            _dialogs.Answers.Enqueue(WriteSource());
            await import.PickWorkbookCommand.ExecuteAsync(null);

            import.AttributeCount = 0;

            Assert.False(import.CanImport);
            Assert.Equal("Sheet 1 \"People\", C2: \"North\" is not an option Id.", import.Problem);
        }


        // === project page ===

        [Fact]
        public async Task ASettingIsSavedTheMomentItChanges()
        {
            await Import();

            _project.FillFreeSeats = true;
            _project.ProcedureIndex = 1;

            (Project saved, _) = ProjectFile.Load(InFolder("staff.allocation"));
            Assert.True(saved.Rules.FillFreeSeats);
            Assert.Equal(AllocationProcedure.RankByRank, saved.Rules.Procedure);
        }

        [Fact]
        public async Task ARunStoresTheResultAndShowsTheResultTab()
        {
            await Import();

            await _project.AllocateCommand.ExecuteAsync(null);

            Assert.True(_project.IsIdle);
            Assert.Equal(ProjectViewModel.ResultTab, _project.SelectedTabIndex);
            Assert.True(_project.HasResult);
            Assert.Equal(new ResultTile("Fully allocated", "1", "of 2"), _project.Result.Tiles[0]);
            Assert.Equal(new ResultTile("Not fully allocated", "1", "of 2"), _project.Result.Tiles[1]);
            Assert.Equal(new ResultTile("First choice granted", "1", "of 2"), _project.Result.Tiles[2]);
            Assert.Equal("Lottery number, seed 1", _project.Result.RunText);
            ProjectResult saved = ProjectFile.Load(InFolder("staff.allocation")).Project.Result!;
            Assert.Equal(1, saved.Seed);
            Assert.Equal(new[] { 1, 2 }, saved.LotteryNumbers!.Values.Order());
        }

        // the example projects open and allocate as they ship
        [Theory]
        [InlineData("Vacation weeks")]
        [InlineData("Team day workshops")]
        public async Task TheExamplesOpenAndAllocate(string name)
        {
            string path = InFolder(name + ".allocation");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Samples", name + ".allocation"), path);
            _dialogs.Answers.Enqueue(path);

            await _start.OpenProjectCommand.ExecuteAsync(null);
            await _project.AllocateCommand.ExecuteAsync(null);

            Assert.True(_project.HasResult);
        }

        // Ada and Ben both wished for Art; one gets it, the other the free seat in Music
        [Fact]
        public async Task TheResultCountsTheChoicesAndTheSeats()
        {
            await Import();
            _project.FillFreeSeats = true;

            await _project.AllocateCommand.ExecuteAsync(null);

            Assert.Equal(new[] { new ChoicePart("1st choice", 1, 0), new ChoicePart("Free seat", 1, ChoicePart.FreeSeat), new ChoicePart("Not allocated", 0, ChoicePart.NotAllocated) }, _project.Result.Choices);
            Assert.Equal("2 participants", _project.Result.ChoicesTotalText);
            Assert.Equal(new[] { "1st", "Free seat" }, _project.Result.ParticipantTable.Rows.Select(row => row.Cells[4].Text).Order());
            Assert.Equal(new[] { "1", "2" }, _project.Result.ParticipantTable.Rows.Select(row => row.Cells[5].Text).Order());

            // the free seat is marked like one set by hand: its glyph and fill in the cell, a box of its own beside it
            TableRow drawn = _project.Result.ParticipantTable.Rows.Single(row => row.Cells[4].Text == "Free seat");
            Assert.Equal(ResultViewModel.FreeSeatGlyph, drawn.Cells[3].Glyph);
            Assert.Equal(CellSeverity.Drawn, drawn.Cells[3].Severity);
            _project.Result.ParticipantTable.SetChecked(_project.Result.ParticipantTable.Rows.Select(row => (row, row == drawn)));
            Assert.Contains(Assert.Single(_project.Result.Reasons).Lines, line => line.Kind == ReasonKind.FreeSeat && line.Title == "Music");

            BarCell art = Assert.IsType<BarCell>(_project.Result.OptionTable.Rows[0].Cells[3]);
            Assert.Equal("1 / 1", art.Text);
            Assert.Equal(new ChoicePart("1st choice", 1, 0), art.Parts[0]);
            Assert.Equal(new ResultTile("Free seats", "0", "of 2"), _project.Result.Tiles[3]);
        }

        // the one left without is given Music in their option cell: marked, warned (never wished), counted, saved,
        // undone, full for the other one, and kept by a new run that is told so
        [Fact]
        public async Task AParticipantMovedByHandIsMarkedSavedAndKept()
        {
            await Import();
            await _project.AllocateCommand.ExecuteAsync(null);
            TableRow loser = Assert.Single(_project.Result.ParticipantTable.Rows, row => row.IsChecked);
            int loserId = int.Parse(loser.Cells[0].Text);

            loser.Cells[3].Text = "Music";

            TableRow moved = _project.Result.ParticipantTable.Rows.Single(row => row.Cells[0].Text == loserId.ToString());
            Assert.Equal("Music", moved.Cells[3].Text);
            Assert.Equal(ResultViewModel.PencilGlyph, moved.Cells[3].Glyph);
            Assert.Equal(CellSeverity.Marked, moved.Cells[3].Severity);
            Assert.Equal("By hand", moved.Cells[4].Text);
            Assert.Equal(new ResultTile("Changed by hand", "1", "of 2"), _project.Result.Tiles[4]);
            Assert.Equal(new[] { 2 }, Saved(InFolder("staff.allocation")).Result!.ByHand[loserId]);

            // the details pane: a yellow reason box for the option set by hand, and Music in the options view lists them so
            _project.Result.ParticipantTable.SetChecked([(moved, true)]);
            Assert.Contains(Assert.Single(_project.Result.Reasons).Lines, line => line.Kind == ReasonKind.ByHand && line.Title == "Music");
            _project.Result.View = ResultView.Options;
            _project.Result.OptionTable.SetChecked([(_project.Result.OptionTable.Rows[1], true)]);
            ParticipantReasons takers = Assert.Single(_project.Result.Reasons);
            Assert.Equal("Music", takers.Name);
            Assert.Equal(ReasonKind.ByHand, Assert.Single(takers.Lines).Kind);
            _project.Result.View = ResultView.Participants;

            _project.UndoCommand.Execute(null);
            Assert.Empty(Saved(InFolder("staff.allocation")).Result!.ByHand);
            _project.RedoCommand.Execute(null);

            // Music is full: listed for the other one with how full it is, but not to be picked;
            // typed into their cell, it puts their option back
            TableRow winner = _project.Result.ParticipantTable.Rows.Single(row => row.Cells[0].Text != loserId.ToString());
            string before = winner.Cells[3].Text;
            TableColumn allocated = _project.Result.ParticipantTable.Columns.Single(column => column.CellIndex == 3);
            TableChoice music = allocated.ChoicesFor!(winner).Single(choice => choice.Text == "Music");
            Assert.Equal(new TableChoice("Music", "1 / 1", IsEnabled: false), music);
            Assert.Contains(allocated.ChoicesFor!(winner), choice => choice.Text == before && choice.IsEnabled);
            winner.Cells[3].Text = "Music";
            winner = _project.Result.ParticipantTable.Rows.Single(row => row.Cells[0].Text != loserId.ToString());
            Assert.Equal(before, winner.Cells[3].Text);
            Assert.Empty(Saved(InFolder("staff.allocation")).Result!.SetByHand(int.Parse(winner.Cells[0].Text)));

            // the loser kept by the next run
            _project.AskKeepByHand = count => Task.FromResult(count == 1 ? KeepByHand.Keep : KeepByHand.Cancel);
            await _project.AllocateCommand.ExecuteAsync(null);

            Project saved = Saved(InFolder("staff.allocation"));
            Assert.Equal(new[] { 2 }, saved.Result!.Assignments[loserId]);
            Assert.Equal(new[] { 2 }, saved.Result.SetByHand(loserId));
        }

        // the result grouped by an attribute groups the export the same way, and the file keeps it
        [Fact]
        public async Task GroupingTheResultIsSaved()
        {
            await Import();
            await _project.AllocateCommand.ExecuteAsync(null);

            _project.Result.ParticipantTable.GroupColumn = _project.Result.GroupColumns.Single(column => column.Header == "Team");

            Assert.Equal("Team", ProjectFile.Load(InFolder("staff.allocation")).Project.GroupAttribute);
            Assert.Equal(2, _project.Result.ParticipantTable.Groups.Count);

            // grouped by the option: one group per option, kept through an edit, and the file keeps the attribute
            TableColumn allocated = _project.Result.GroupColumns.Single(column => column.Header == "Allocated");
            _project.Result.ParticipantTable.GroupColumn = allocated;
            Assert.Equal("Team", ProjectFile.Load(InFolder("staff.allocation")).Project.GroupAttribute);
            _project.Result.ParticipantTable.Rows[0].Cells[3].Text = string.Empty;
            Assert.Equal("Allocated", _project.Result.ParticipantTable.GroupColumn?.Header);
        }

        // without free seats the one who lost Art is left without: ticked at once, with the reasons beside
        [Fact]
        public async Task TheResultTicksThoseLeftShortAndShowsTheReasonsOfTheTicked()
        {
            await Import();
            await _project.AllocateCommand.ExecuteAsync(null);

            TableRow loser = Assert.Single(_project.Result.ParticipantTable.Rows, row => row.IsChecked);
            ParticipantReasons reasons = Assert.Single(_project.Result.Reasons);
            Assert.Equal(loser.Cells[1].Text, reasons.Name);
            Assert.Equal(new[] { "1st Art: full" }, reasons.Lines.Select(line => line.Text));
            Assert.Equal(ReasonKind.Missed, Assert.Single(reasons.Lines).Kind);
            Assert.EndsWith("\u00B7 0/1", reasons.Meta);
            Assert.Equal("1", _project.Result.SeedText);
            Assert.True(_project.Result.HasProblems);

            // every ticked row shows, in the order of the table, and none shows the hint
            _project.Result.ParticipantTable.CheckAll(true);
            Assert.Equal(new[] { "Ada", "Ben" }, _project.Result.Reasons.Select(item => item.Name));
            _project.Result.ParticipantTable.CheckAll(false);
            Assert.True(_project.Result.HasNoReasons);

            // the button at the foot ticks the problems again, and only them
            _project.Result.ParticipantTable.CheckAll(true);
            _project.Result.SelectProblems();
            Assert.Equal(loser.Cells[1].Text, Assert.Single(_project.Result.Reasons).Name);
        }

        [Fact]
        public async Task AFixedSeedStartsWithTheSeedOfTheLastRunAndRepeatsIt()
        {
            await Import();
            await _project.AllocateCommand.ExecuteAsync(null);

            _project.UseFixedSeed = true;
            Assert.Equal(1, _project.FixedSeed);
            Assert.Equal(1, _session.Project!.FixedSeed);

            _project.FixedSeed = 42;
            await _project.AllocateCommand.ExecuteAsync(null);
            Assert.Equal(42, _session.Project!.Result!.Seed);

            // off, a run draws a fresh seed again
            _project.UseFixedSeed = false;
            Assert.Null(_session.Project!.FixedSeed);
        }

        [Fact]
        public async Task TheExportWritesTheGroupedWorkbookAndTheCsv()
        {
            await Import();
            _project.FillFreeSeats = true;
            await _project.AllocateCommand.ExecuteAsync(null);
            _project.Result.ParticipantTable.GroupColumn = _project.Result.GroupColumns.Single(column => column.Header == "Team");

            _dialogs.Answers.Enqueue(InFolder("result.xlsx"));
            await _project.ExportWorkbookCommand.ExecuteAsync(null);
            _dialogs.Answers.Enqueue(InFolder("result.csv"));
            await _project.ExportCsvCommand.ExecuteAsync(null);

            using var workbook = new XLWorkbook(InFolder("result.xlsx"));
            Assert.Equal(new[] { "Participants", "Options", "Groups", "Lottery record" }, workbook.Worksheets.Select(sheet => sheet.Name));
            Assert.Equal(3, File.ReadAllLines(InFolder("result.csv")).Length);
            Assert.True(File.Exists(InFolder("result lottery record.csv")));
            Assert.Equal("save Csv staff result", _dialogs.Calls.Last());
            Assert.False(_project.ExportFailed);
        }

        [Fact]
        public async Task OpeningAnotherProjectStartsThePageOver()
        {
            await Import();
            await _project.AllocateCommand.ExecuteAsync(null);

            _dialogs.Answers.Enqueue(InFolder("empty.allocation"));
            await _start.NewProjectCommand.ExecuteAsync(null);

            Assert.Equal(0, _project.SelectedTabIndex);
            Assert.False(_project.HasResult);
            Assert.Equal(new[] { "empty", "staff" }, _start.RecentProjects.Select(item => item.Name));
        }


        // === editing and undo ===

        private static Project Saved(string path) => ProjectFile.Load(path).Project;

        [Fact]
        public async Task AnEditIsSavedAsTyped()
        {
            await Import();

            _project.OptionTable.Table.Rows[1].Cells[2].Text = "four";
            _project.ParticipantTable.Table.Rows[1].Cells[3].Text = "Music";

            Project saved = Saved(InFolder("staff.allocation"));
            Assert.Equal("four", saved.Data.Options[1].Capacity);
            Assert.Equal(new[] { "Music" }, saved.Data.Participants[1].Priorities);
            Assert.True(_project.OptionTable.HasErrors);
        }

        // a number imported stays a number while its text is the same, and an edited one becomes text
        [Fact]
        public async Task AnUntouchedCellKeepsItsType()
        {
            await Import();

            _project.ParticipantTable.Table.Rows[0].Cells[2].Text = "East";

            Project saved = Saved(InFolder("staff.allocation"));
            Assert.Equal("East", saved.Data.Participants[0].Attributes[0].Text);
            Assert.Equal("Ada", saved.Data.Participants[0].Name.Text);
        }

        [Fact]
        public async Task APasteIsOneStepToUndo()
        {
            await Import();

            _project.OptionTable.Table.Paste(0, 1, "Drawing\t3\nSinging\t4\nDance\t5");

            Assert.Equal(3, _project.OptionTable.Table.Rows.Count);
            Assert.True(_project.CanUndo);
            _project.UndoCommand.Execute(null);

            Assert.Equal(new[] { "Art", "Music" }, _project.OptionTable.Table.Rows.Select(row => row.Cells[1].Text));
            Assert.Equal(new[] { "Art", "Music" }, Saved(InFolder("staff.allocation")).Data.Options.Select(option => option.Name.Text));
            Assert.False(_project.CanUndo);
            Assert.True(_project.CanRedo);
        }

        [Fact]
        public async Task RedoPutsTheChangeBackAndANewEditDropsIt()
        {
            await Import();
            _project.OptionTable.Table.Rows[0].Cells[1].Text = "Painting";
            _project.UndoCommand.Execute(null);

            _project.RedoCommand.Execute(null);
            Assert.Equal("Painting", _project.OptionTable.Table.Rows[0].Cells[1].Text);

            _project.UndoCommand.Execute(null);
            _project.OptionTable.Table.Rows[1].Cells[2].Text = "2";
            Assert.False(_project.CanRedo);
        }

        // the priorities are checked again after an option is renamed and after the undo:
        // the priority naming Art turns red and back
        [Fact]
        public async Task UndoChecksTheTablesAgain()
        {
            await Import();

            _project.OptionTable.Table.Rows[0].Cells[1].Text = "Painting";
            Assert.True(_project.ParticipantTable.HasErrors);

            _project.UndoCommand.Execute(null);
            Assert.False(_project.ParticipantTable.HasErrors);
        }

        [Fact]
        public async Task UndoReachesTheSettingsToo()
        {
            await Import();

            _project.FillFreeSeats = true;
            _project.UndoCommand.Execute(null);

            Assert.False(_project.FillFreeSeats);
            Assert.False(Saved(InFolder("staff.allocation")).Rules.FillFreeSeats);
        }

        [Fact]
        public async Task MorePrioritiesAddTheirColumns()
        {
            await Import();

            _project.PriorityCount = 3;

            Assert.Equal(3, _project.ParticipantTable.PriorityColumnCount);
            _project.UndoCommand.Execute(null);
            Assert.Equal(1, _project.ParticipantTable.PriorityColumnCount);
        }

        [Fact]
        public async Task ErrorsStopTheRun()
        {
            await Import();
            _project.ParticipantTable.Table.Rows[0].Cells[0].Text = "x";

            await _project.AllocateCommand.ExecuteAsync(null);

            Assert.True(_project.IsFailed);
            Assert.False(_project.HasResult);
        }

        // the result stays after an edit, says the data changed, and drops a participant that is gone
        [Fact]
        public async Task AnEditKeepsTheResultWithANote()
        {
            await Import();
            await _project.AllocateCommand.ExecuteAsync(null);

            _project.ParticipantTable.Table.Rows[1].IsChecked = true;
            _project.ParticipantTable.Table.RemoveChecked();

            Assert.True(_project.HasResult);
            Assert.Single(_project.Result.ParticipantTable.Rows);
            Assert.True(_project.Result.DataChanged);
            Assert.True(Saved(InFolder("staff.allocation")).Result!.DataChanged);
        }

        [Fact]
        public async Task OpeningAProjectStartsANewHistory()
        {
            await Import();
            _project.FillFreeSeats = true;

            _session.Open(InFolder("staff.allocation"));

            Assert.False(_project.CanUndo);
        }


        // === renaming ===

        [Fact]
        public async Task ARenameMovesTheFileAndTheRecentEntry()
        {
            await Import();
            _project.FillFreeSeats = true;

            Assert.Null(_project.Rename("  vacation 2027 "));

            Assert.Equal("vacation 2027", _project.Name);
            Assert.True(File.Exists(InFolder("vacation 2027.allocation")));
            Assert.False(File.Exists(InFolder("staff.allocation")));
            Assert.Equal(new[] { InFolder("vacation 2027.allocation") }, _recent.RecentProjects.Select(item => item.Path));
            Assert.True(_project.CanUndo);

            _project.ProcedureIndex = 1;
            Assert.Equal(AllocationProcedure.RankByRank, Saved(InFolder("vacation 2027.allocation")).Rules.Procedure);
        }

        [Fact]
        public async Task ARenameRefusesANameThatIsTakenOrNoFileName()
        {
            await Import();
            File.WriteAllText(InFolder("other.allocation"), "{}");

            Assert.Equal("\"other\" is in this folder already.", _project.Rename("other"));
            Assert.StartsWith("A file name cannot be empty", _project.Rename("a/b"));
            Assert.StartsWith("A file name cannot be empty", _project.Rename(" "));
            Assert.Equal("staff", _project.Name);
            Assert.True(File.Exists(InFolder("staff.allocation")));
        }

        [Fact]
        public async Task OnlyTheCaseOfTheNameCanChange()
        {
            await Import();

            Assert.Null(_project.Rename("Staff"));

            Assert.Equal("Staff", _project.Name);
            Assert.Equal(new[] { "Staff.allocation" }, Directory.GetFiles(_folder, "*.allocation").Select(Path.GetFileName));
        }


        // === priority and attribute columns ===

        [Fact]
        public async Task APriorityColumnIsAddedAndRemovedWithWhatWasPicked()
        {
            await Import();
            _project.ParticipantTable.Table.Rows[0].Cells[3].Text = "Art";
            _project.AddPriority();
            _project.ParticipantTable.Table.Rows[0].Cells[4].Text = "Music";
            Assert.Equal(2, _project.ParticipantTable.PriorityColumnCount);

            _project.RemoveColumn(_project.ParticipantTable.Table.Columns.Single(column => column.Header == "Priority 2"));

            Assert.Equal(1, _project.ParticipantTable.PriorityColumnCount);
            Project saved = Saved(InFolder("staff.allocation"));
            Assert.Equal(1, saved.Rules.PriorityCount);
            Assert.Equal(new[] { "Art" }, saved.Data.Participants[0].Priorities);

            _project.UndoCommand.Execute(null);
            Assert.Equal(2, _project.ParticipantTable.PriorityColumnCount);
            Assert.Equal("Music", _project.ParticipantTable.Table.Rows[0].Cells[4].Text);
        }

        [Fact]
        public async Task AnAttributeIsAddedRenamedAndRemovedWithItsValues()
        {
            await Import();

            string name = _project.AddAttribute();
            Assert.Equal("Attribute 1", name);
            TableColumn added = _project.ParticipantTable.Table.Columns.Single(column => column.Header == name);
            _project.ParticipantTable.Table.Rows[0].Cells[added.CellIndex].Text = "Blue";

            Assert.Null(_project.RenameAttribute(added, " Colour "));
            Project saved = Saved(InFolder("staff.allocation"));
            Assert.Equal(new[] { "Team", "Colour" }, saved.Data.AttributeNames);
            Assert.Equal("Blue", saved.Data.Participants[0].Attributes[1].Text);
            Assert.Equal("Colour", added.Header);

            TableColumn team = _project.ParticipantTable.Table.Columns.Single(column => column.Header == "Team");
            _project.RemoveAttribute(team);
            saved = Saved(InFolder("staff.allocation"));
            Assert.Equal(new[] { "Colour" }, saved.Data.AttributeNames);
            Assert.Equal("Blue", saved.Data.Participants[0].Attributes[0].Text);
            Assert.Equal("Art", saved.Data.Participants[0].Priorities[0]);

            _project.UndoCommand.Execute(null);
            Assert.Equal(new[] { "Team", "Colour" }, _project.ParticipantTable.AttributeNames);
            Assert.Equal("North", _project.ParticipantTable.Table.Rows[0].Cells[2].Text);
        }

        [Fact]
        public async Task AnAttributeTakesNoNameThatIsTakenOrEmpty()
        {
            await Import();
            TableColumn team = _project.ParticipantTable.Table.Columns.Single(column => column.Header == "Team");

            Assert.NotNull(_project.RenameAttribute(team, "  "));
            Assert.NotNull(_project.RenameAttribute(team, "name"));
            Assert.NotNull(_project.RenameAttribute(team, "Priority 1"));
            Assert.Null(_project.RenameAttribute(team, "TEAM"));
            Assert.Equal("TEAM", Saved(InFolder("staff.allocation")).Data.AttributeNames[0]);
        }

        [Fact]
        public async Task AFirstPriorityColumnGoesAndTheLaterRanksMoveUp()
        {
            await Import();
            _project.AddPriority();
            _project.ParticipantTable.Table.Rows[0].Cells[3].Text = "Art";
            _project.ParticipantTable.Table.Rows[0].Cells[4].Text = "Music";

            _project.RemoveColumn(_project.ParticipantTable.Table.Columns.Single(column => column.Header == "Priority 1"));

            Project saved = Saved(InFolder("staff.allocation"));
            Assert.Equal(1, saved.Rules.PriorityCount);
            Assert.Equal(new[] { "Music" }, saved.Data.Participants[0].Priorities);
            Assert.Equal("Priority 1", _project.ParticipantTable.Table.Columns[^1].Header);
        }

        [Fact]
        public async Task TheLastPriorityColumnCanGoAndNoMore()
        {
            await Import();

            _project.RemovePriority(0);
            _project.RemovePriority(0);

            Assert.Equal(0, _project.ParticipantTable.PriorityColumnCount);
            Assert.Equal(0, Saved(InFolder("staff.allocation")).Rules.PriorityCount);
        }
    }
}
