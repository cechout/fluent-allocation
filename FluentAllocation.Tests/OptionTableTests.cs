using System.Linq;
using ClosedXML.Excel;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using FluentAllocation.ViewModels;
using Xunit;
using static FluentAllocation.Tests.Workbooks;

namespace FluentAllocation.Tests
{
    // the table of the Options step:
    // the wishes counted per option, the bars of the demand and of the seats, and the problems of a cell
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

            Assert.Equal(new[] { "Id", "Name", "Capacity", "First choices", "All wishes", "Demand" }, options.Table.Columns.Select(column => column.Header));
            Assert.Equal(new[] { "1", "Art", "1", "1", "1", "1 / 1" }, options.Table.Rows[0].Cells.Select(cell => cell.Text));
            Assert.Equal(new[] { "2", "Music", "2", "1", "2", "2 / 2" }, options.Table.Rows[1].Cells.Select(cell => cell.Text));
            Assert.Equal("3 seats for 2 participants", options.SeatsText);
            Assert.False(options.HasProblems);
        }

        [Fact]
        public void TheDemandBarsCompareTheWishesWithTheCapacity()
        {
            ProjectViewModel project = Project();
            OptionTableViewModel options = project.OptionTable;
            var art = (BarCell)options.Table.Rows[0].Cells[5];
            var music = (BarCell)options.Table.Rows[1].Cells[5];

            // Music holds 2 against the 1 of Art, so its bar is the longest; it is wished once first and once second
            Assert.Equal(0.5, art.Share);
            Assert.Equal(1, music.Share);
            Assert.Equal(new[] { 1, 1 }, music.Parts.Where(part => part.Kind >= 0).Select(part => part.Count));
            Assert.Empty(music.Overflow);
            Assert.Equal("2 of 3 available seats", options.SeatsNeededText);
            Assert.Equal(new[] { new ChoicePart("Needed", 2, ChoicePart.Covered), new ChoicePart("To spare", 1, ChoicePart.NotAllocated) }, options.SeatParts);
            Assert.Empty(options.SeatOverflow);
            Assert.False(options.HasCrowded);

            // with no seat left in Art its one first wish is too many and goes into the bar past the capacity
            options.Table.Rows[0].Cells[2].Text = "0";

            Assert.Equal("1 / 0", art.Text);
            Assert.Equal(0, art.Parts.Sum(part => part.Count));
            Assert.Equal(new[] { 1 }, art.Overflow.Select(part => part.Count));
            Assert.Equal("1 of 2 options", options.CrowdedCountText);
            Assert.Equal(new[] { new CrowdedOption("Art", "1 first wish for 0 seats") }, options.Crowded);

            // two options each make 4 needed for 2 seats
            project.OptionsPerParticipant = 2;

            Assert.Equal("4 of 2 available seats", options.SeatsNeededText);
            Assert.Equal(new[] { new ChoicePart("Covered", 2, ChoicePart.Covered) }, options.SeatParts);
            Assert.Equal(new[] { new ChoicePart("Missing", 2, ChoicePart.Missing) }, options.SeatOverflow);
        }

        [Fact]
        public void AllWishesThatCountStayAllWhenAPriorityIsAdded()
        {
            ProjectViewModel project = Project();

            Assert.Equal("All 2", project.CountedWishesText);

            project.AddPriority();
            Assert.Equal("All 3", project.CountedWishesText);

            // fewer stay fewer
            project.CountedWishes = 1;
            project.AddPriority();
            Assert.Equal("1 of 4", project.CountedWishesText);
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
