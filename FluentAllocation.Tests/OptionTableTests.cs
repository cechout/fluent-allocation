using System.Linq;
using ClosedXML.Excel;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using FluentAllocation.ViewModels;
using Xunit;
using static FluentAllocation.Tests.Workbooks;

namespace FluentAllocation.Tests
{
    public class OptionTableTests
    {
        // Ada wants Art then Music, Ben only Music; the options are Art (1, 1 seat) and Music (2, 2 seats)
        private static ProjectViewModel Project()
        {
            object?[][] participants = { Row(1, "Ada", "North", 1, 2), Row(2, "Ben", "South", 2) };
            object?[][] options = { Row(1, "Art", 1), Row(2, "Music", 2) };
            using XLWorkbook workbook = Source(participants, options, new[] { "Team" });
            SourceLayout layout = Layout(participants, options, 1);
            var session = new Services.ProjectSession(new FakeRecent());
            var project = new ProjectViewModel(session, new FakeDialogs());
            session.Create(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"options-{System.Guid.NewGuid():N}.allocation"),
                Models.Project.FromImport(SourceWorkbookReader.Read(workbook, layout), layout));
            return project;
        }

        [Fact]
        public void TheOptionsComeFromTheProjectWithTheirWishesCounted()
        {
            OptionTableViewModel options = Project().OptionTable;

            Assert.Equal(new[] { "Id", "Name", "Capacity", "First choices", "All wishes" }, options.Table.Columns.Select(column => column.Header));
            Assert.Equal(new[] { "1", "Art", "1", "1", "1" }, options.Table.Rows[0].Cells.Select(cell => cell.Text));
            Assert.Equal(new[] { "2", "Music", "2", "1", "2" }, options.Table.Rows[1].Cells.Select(cell => cell.Text));
            Assert.Equal("3 seats for 2 participants", options.SeatsText);
            Assert.False(options.HasProblems);
        }

        [Fact]
        public void ACapacityThatIsNotANumberIsAnError()
        {
            OptionTableViewModel options = Project().OptionTable;

            options.Table.Rows[0].Cells[2].Text = "one";

            Assert.True(options.HasErrors);
            Assert.Equal(CellSeverity.Error, options.Table.Rows[0].Cells[2].Severity);
            Assert.Equal("2 seats for 2 participants", options.SeatsText);
        }

        [Fact]
        public void ADuplicateNameIsAnError()
        {
            OptionTableViewModel options = Project().OptionTable;

            options.Table.Rows[1].Cells[1].Text = "art";

            Assert.Equal(CellSeverity.Error, options.Table.Rows[0].Cells[1].Severity);
            Assert.Equal(CellSeverity.Error, options.Table.Rows[1].Cells[1].Severity);
        }

        [Fact]
        public void ARenamedOptionMakesThePrioritiesThatNamedItAnError()
        {
            ProjectViewModel project = Project();

            project.OptionTable.Table.Rows[0].Cells[1].Text = "Painting";

            Assert.Equal(CellSeverity.Error, project.ParticipantTable.Table.Rows[0].Cells[3].Severity);
            Assert.Equal(new[] { "Painting", "Music" }, project.ParticipantTable.Table.Columns[3].Choices);
        }

        [Fact]
        public void AChangedWishIsCountedAgain()
        {
            ProjectViewModel project = Project();

            project.ParticipantTable.Table.Rows[1].Cells[3].Text = "Art";

            Assert.Equal("2", project.OptionTable.Table.Rows[0].Cells[3].Text);
            Assert.Equal("0", project.OptionTable.Table.Rows[1].Cells[3].Text);
        }
    }
}
