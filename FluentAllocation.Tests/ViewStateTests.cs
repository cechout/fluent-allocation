using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Services;
using FluentAllocation.ViewModels;
using FluentAllocation.ViewModels.Table;
using Xunit;
using static FluentAllocation.Tests.Workbooks;

namespace FluentAllocation.Tests
{
    // how a table and a project were looked at, kept and put back
    public sealed class ViewStateTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "FluentAllocation.Tests", Guid.NewGuid().ToString("N"));

        public ViewStateTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try { Directory.Delete(_folder, true); }
            catch { /* a temp folder left behind costs nothing */ }
        }

        // Id, Name, Team
        private static TableModel Table()
        {
            var table = new TableModel("person", "people", () => new TableRow(new[] { "", "", "" }));
            table.SetColumns(new[] { new TableColumn("Id", 0, 1), new TableColumn("Name", 1, 2), new TableColumn("Team", 2, 1) });
            table.SetRows(new[] { new TableRow(new[] { "1", "Ben", "North" }), new TableRow(new[] { "2", "Ada", "South" }) });
            return table;
        }


        // === table ===

        [Fact]
        public void AViewPutBackOnAnotherTableLooksTheSame()
        {
            TableModel table = Table();
            table.SetWeights(new Dictionary<TableColumn, double> { [table.Columns[1]] = 3.5 });
            table.Columns[2].IsVisible = false;
            table.Sort(table.Columns[1], TableSortDirection.Descending);
            table.GroupColumn = table.Columns[2];
            table.SetCollapsed("North", true);

            TableModel other = Table();
            other.ApplyView(table.CaptureView());

            Assert.Equal(3.5, other.Columns[1].Weight);
            Assert.False(other.Columns[2].IsVisible);
            Assert.Equal(TableSortDirection.Descending, other.Columns[1].SortDirection);
            Assert.Equal(TableSortDirection.None, other.Columns[0].SortDirection);
            Assert.Equal("Team", other.GroupColumn?.Header);
            Assert.True(other.IsCollapsed("North"));
            Assert.Equal(new[] { "Ben", "Ada" }, other.VisibleRows.Select(row => row.Cells[1].Text));
        }

        [Fact]
        public void PuttingAViewBackIsNoChangeOfTheView()
        {
            TableModel table = Table();
            int changes = 0;
            table.ViewChanged += () => changes++;

            table.ApplyView(new TableViewData { SortColumn = "Name", Hidden = ["Team"], Collapsed = ["South"] });
            Assert.Equal(0, changes);

            table.Sort(table.Columns[0], TableSortDirection.Ascending);
            table.SetCollapsed("South", false);
            table.Columns[2].IsVisible = true;
            Assert.Equal(3, changes);
        }

        [Fact]
        public void AViewKeepsAtLeastOneColumnShown()
        {
            TableModel table = Table();

            table.ApplyView(new TableViewData { Hidden = ["Id", "Name", "Team"] });

            Assert.Equal(new[] { "Id" }, table.VisibleColumns.Select(column => column.Header));
        }


        // === project ===

        private string WriteProject()
        {
            string source = Path.Combine(_folder, "staff.xlsx");
            using (XLWorkbook workbook = Source(new[] { Row(1, "Ada", "North", 1), Row(2, "Ben", "South", 1) }, new[] { Row(1, "Art", 1), Row(2, "Music", 1) }, new[] { "Team" }))
            {
                workbook.SaveAs(source);
            }
            return source;
        }

        private async Task<(ProjectSession Session, string Path)> Imported(FakeViews views)
        {
            var dialogs = new FakeDialogs();
            var recent = new FakeRecent();
            var session = new ProjectSession(recent);
            var start = new StartViewModel(session, dialogs, recent);
            _ = new ProjectViewModel(session, dialogs, () => 1, views);
            start.ShowImport = async import =>
            {
                await import.PickWorkbookCommand.ExecuteAsync(null);
                return import.CanImport;
            };
            dialogs.Answers.Enqueue(WriteProject());
            string path = Path.Combine(_folder, "staff.allocation");
            dialogs.Answers.Enqueue(path);
            await start.ImportCommand.ExecuteAsync(null);
            return (session, path);
        }

        [Fact]
        public async Task AProjectOpensAgainAsItWasLookedAt()
        {
            var views = new FakeViews();
            (ProjectSession session, string path) = await Imported(views);
            var dialogs = new FakeDialogs();
            var first = new ProjectViewModel(session, dialogs, () => 1, views);
            first.ParticipantTable.Table.Sort(first.ParticipantTable.Table.Columns[1], TableSortDirection.Descending);
            first.SelectedStepIndex = 1;

            var reopened = new ProjectSession(new FakeRecent());
            reopened.Open(path);
            var second = new ProjectViewModel(reopened, dialogs, () => 1, views);

            Assert.Equal(1, second.SelectedStepIndex);
            Assert.Equal(TableSortDirection.Descending, second.ParticipantTable.Table.Columns[1].SortDirection);
            Assert.Equal(new[] { "Ben", "Ada" }, second.ParticipantTable.Table.VisibleRows.Select(row => row.Cells[1].Text));
        }

        [Fact]
        public async Task OpeningAProjectSavesNoView()
        {
            var views = new FakeViews();
            (ProjectSession session, _) = await Imported(views);
            int saves = views.Saves;

            _ = new ProjectViewModel(session, new FakeDialogs(), () => 1, views);

            Assert.Equal(saves, views.Saves);
        }

        [Fact]
        public async Task TheViewFollowsARename()
        {
            var views = new FakeViews();
            (ProjectSession session, string path) = await Imported(views);
            var project = new ProjectViewModel(session, new FakeDialogs(), () => 1, views);
            project.SelectedStepIndex = 2;

            Assert.Null(project.Rename("team"));

            string renamed = Path.Combine(_folder, "team.allocation");
            Assert.Null(views.ViewOf(path));
            Assert.Equal(2, views.ViewOf(renamed)?.Step);
        }
    }
}
