using System.Linq;
using ClosedXML.Excel;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using FluentAllocation.ViewModels;
using Xunit;
using static FluentAllocation.Tests.Workbooks;

namespace FluentAllocation.Tests
{
    // the table of the Participants step:
    // its columns and cells from a project, and the problems of a cell the moment it is typed
    public class ParticipantTableTests
    {
        // Ada wants Art then Music, Ben only Music; the options are Art (1) and Music (2)
        private static ParticipantTableViewModel Table()
        {
            object?[][] participants = { Row(1, "Ada", "North", 1, 2), Row(2, "Ben", "South", 2) };
            object?[][] options = { Row(1, "Art", 1), Row(2, "Music", 1) };
            using XLWorkbook workbook = Source(participants, options, new[] { "Team" });
            SourceLayout layout = Layout(participants, options, 1);
            var table = new ParticipantTableViewModel();
            table.Load(Project.FromImport(SourceWorkbookReader.Read(workbook, layout), layout));
            return table;
        }

        [Fact]
        public void TheColumnsAndCellsComeFromTheProject()
        {
            ParticipantTableViewModel table = Table();

            Assert.Equal(new[] { "Id", "Name", "Team", "Priority 1", "Priority 2" }, table.Table.Columns.Select(column => column.Header));
            Assert.Equal(new[] { "1", "Ada", "North", "Art", "Music" }, table.Table.Rows[0].Cells.Select(cell => cell.Text));
            Assert.Equal(new[] { "2", "Ben", "South", "Music", "" }, table.Table.Rows[1].Cells.Select(cell => cell.Text));
            Assert.False(table.HasProblems);
        }

        [Fact]
        public void AnOptionThatDoesNotExistIsAnErrorTheMomentItIsTyped()
        {
            ParticipantTableViewModel table = Table();

            table.Table.Rows[1].Cells[4].Text = "Dance";

            Assert.Equal(CellSeverity.Error, table.Table.Rows[1].Cells[4].Severity);
            Assert.Equal("No option is called \"Dance\".", table.Table.Rows[1].Cells[4].Problem);
            Assert.True(table.HasErrors);
            Assert.Equal("1 error. Errors stop the allocation.", table.ProblemSummary);
        }

        [Fact]
        public void ARepeatedPriorityIsAWarning()
        {
            ParticipantTableViewModel table = Table();

            table.Table.Rows[0].Cells[4].Text = "art";

            Assert.Equal(CellSeverity.Warning, table.Table.Rows[0].Cells[4].Severity);
            Assert.Equal("Repeats priority 1; it will be skipped.", table.Table.Rows[0].Cells[4].Problem);
            Assert.False(table.HasErrors);
        }

        [Fact]
        public void APriorityMayNameTheOptionById()
        {
            ParticipantTableViewModel table = Table();

            table.Table.Rows[1].Cells[4].Text = "1";

            Assert.Equal(CellSeverity.None, table.Table.Rows[1].Cells[4].Severity);
        }

        [Fact]
        public void ADuplicateIdMarksBothRowsAndFixingItClearsThem()
        {
            ParticipantTableViewModel table = Table();

            table.Table.Rows[1].Cells[0].Text = "1";
            Assert.All(table.Table.Rows, row => Assert.Equal("Id 1 is used 2 times.", row.Cells[0].Problem));
            Assert.Equal("2 errors. Errors stop the allocation.", table.ProblemSummary);

            table.Table.Rows[1].Cells[0].Text = "3";
            Assert.All(table.Table.Rows, row => Assert.Null(row.Cells[0].Problem));
            Assert.False(table.HasProblems);
        }

        [Fact]
        public void AnIdThatIsNotAWholeNumberIsAnError()
        {
            ParticipantTableViewModel table = Table();

            table.Table.Rows[0].Cells[0].Text = "x1";

            Assert.Equal("\"x1\" is not a whole number.", table.Table.Rows[0].Cells[0].Problem);
        }

        [Fact]
        public void AnEmptyProjectHasNoRows()
        {
            var table = new ParticipantTableViewModel();
            table.Load(Project.Empty);

            Assert.True(table.Table.IsEmpty);
            Assert.False(table.HasProblems);
        }

        [Fact]
        public void TheEntriesAreTheCellsAsTyped()
        {
            ParticipantTableViewModel table = Table();
            table.Table.Rows[1].Cells[0].Text = "two";

            Assert.Equal(new[] { "Art", "Music" }, table.Entries()[0].Priorities);
            Assert.Equal(new[] { "Music" }, table.Entries()[1].Priorities);
            Assert.Equal("two", table.Entries()[1].Id);
            Assert.Equal("South", table.Entries()[1].Attributes[0].Text);
        }
    }
}
