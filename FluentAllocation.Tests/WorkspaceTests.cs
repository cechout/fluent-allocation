using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAllocation.Models;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.ViewModels;
using Xunit;
using static FluentAllocation.Tests.Workbooks;

namespace FluentAllocation.Tests
{
    // the session, the start page, the import dialog and the project page together, without a window: the
    // pickers are a queue of answers, the files real ones in a temp folder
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
        public async Task AnImportCreatesTheProjectFileAndOpensIt()
        {
            await Import();

            Assert.True(_session.IsOpen);
            Assert.Equal("staff", _session.Name);
            Assert.True(File.Exists(InFolder("staff.allocation")));
            Assert.Equal("save Project staff", _dialogs.Calls.Last());
            Assert.Equal(new[] { "Ada", "Ben" }, _project.Participants.Select(row => row.Title));
            Assert.Equal("Id 1 · North · Wishes: Art", _project.Participants[0].Detail);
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
            Assert.Empty(_project.Participants);
            Assert.Equal("0 participants", _project.ParticipantsSummary);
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
            Assert.Equal("1 of 2 participants got all their options; 1 are short.", _project.ResultSummary);
            Assert.NotNull(ProjectFile.Load(InFolder("staff.allocation")).Project.Result);
        }

        [Fact]
        public async Task TheExportWritesTheGroupedWorkbookAndTheCsv()
        {
            await Import();
            _project.FillFreeSeats = true;
            await _project.AllocateCommand.ExecuteAsync(null);
            _project.GroupIndex = 1;

            _dialogs.Answers.Enqueue(InFolder("result.xlsx"));
            await _project.ExportWorkbookCommand.ExecuteAsync(null);
            _dialogs.Answers.Enqueue(InFolder("result.csv"));
            await _project.ExportCsvCommand.ExecuteAsync(null);

            using var workbook = new XLWorkbook(InFolder("result.xlsx"));
            Assert.Equal(new[] { "Participants", "Options", "Groups" }, workbook.Worksheets.Select(sheet => sheet.Name));
            Assert.Equal(3, File.ReadAllLines(InFolder("result.csv")).Length);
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
    }
}
