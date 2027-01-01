using System.Collections.Generic;
using System.Linq;
using FluentAllocation.ViewModels;
using FluentAllocation.ViewModels.Table;
using Xunit;

namespace FluentAllocation.Tests
{
    // the model behind a data table:
    // sort, filter, search, the clipboard, ticked rows, groups, the problems to walk and what counts as an edit
    public class TableModelTests
    {
        // Id, Name, Team; rows 10, 2 and 1 in the order of the file
        private static TableModel Table()
        {
            var table = new TableModel("person", "people", () => new TableRow(new[] { "", "", "" }));
            table.SetColumns(new[] { new TableColumn("Id", 0, 1), new TableColumn("Name", 1, 2), new TableColumn("Team", 2, 1) });
            table.SetRows(new[]
            {
                new TableRow(new[] { "10", "Cleo", "North" }),
                new TableRow(new[] { "2", "ada", "South" }),
                new TableRow(new[] { "1", "Ben", "North" })
            });
            table.Sort(table.Columns[0], TableSortDirection.None); // a table starts sorted by its Id; these tests start unsorted
            return table;
        }

        private static string[] Names(TableModel table) => [.. table.VisibleRows.Select(row => row.Cells[1].Text)];

        [Fact]
        public void AGroupLineMovesOnToTheNextColumnWhenItsColumnIsHidden()
        {
            var table = new TableModel("person", "people", () => new TableRow(new[] { "", "", "", "" }));
            table.SetColumns(new[] { new TableColumn("A", 0, 1), new TableColumn("B", 1, 1), new TableColumn("C", 2, 1, startsGroup: true), new TableColumn("D", 3, 1) });

            Assert.True(table.StartsShownGroup(table.Columns[2]));
            Assert.False(table.StartsShownGroup(table.Columns[3]));

            // the line between B and C stays between B and D
            table.Columns[2].IsVisible = false;
            Assert.True(table.StartsShownGroup(table.Columns[3]));

            // a line is never drawn before the first shown column
            table.Columns[0].IsVisible = false;
            table.Columns[1].IsVisible = false;
            Assert.False(table.StartsShownGroup(table.Columns[3]));
        }

        [Fact]
        public void NumbersSortByTheirValueAndTextsWithoutCase()
        {
            TableModel table = Table();

            table.Sort(table.Columns[0], TableSortDirection.Ascending);
            Assert.Equal(new[] { "Ben", "ada", "Cleo" }, Names(table));

            table.Sort(table.Columns[1], TableSortDirection.Descending);
            Assert.Equal(new[] { "Cleo", "Ben", "ada" }, Names(table));
            Assert.Equal(TableSortDirection.None, table.Columns[0].SortDirection);
        }

        [Fact]
        public void AHeaderClickSortsUpThenDownThenNot()
        {
            TableModel table = Table();

            table.CycleSort(table.Columns[0]);
            table.CycleSort(table.Columns[0]);
            Assert.Equal(new[] { "Cleo", "ada", "Ben" }, Names(table));

            table.CycleSort(table.Columns[0]);
            Assert.Equal(new[] { "Cleo", "ada", "Ben" }, Names(table)); // the order of the file
            Assert.Equal(TableSortDirection.None, table.Columns[0].SortDirection);
        }

        [Fact]
        public void AFilterShowsOnlyTheTickedValuesAndSaysSo()
        {
            TableModel table = Table();

            Assert.Equal(new[] { ("North", 2), ("South", 1) }, table.FilterValues(table.Columns[2]).Select(value => (value.Value, value.Count)));

            table.SetFilter(table.Columns[2], new[] { "North" });

            Assert.Equal(new[] { "Cleo", "Ben" }, Names(table));
            Assert.True(table.Columns[2].IsFiltered);
            Assert.Equal("2 of 3 people shown, filtered by Team", table.StatusText);
            Assert.Equal(new[] { true, false }, table.FilterValues(table.Columns[2]).Select(value => value.IsSelected));
        }

        [Fact]
        public void TickingEveryValueClearsTheFilter()
        {
            TableModel table = Table();

            table.SetFilter(table.Columns[2], new[] { "North", "South" });

            Assert.False(table.Columns[2].IsFiltered);
            Assert.Equal("3 people", table.StatusText);
        }

        [Fact]
        public void TheSearchLooksAtEveryShownColumn()
        {
            TableModel table = Table();

            table.SearchText = "south";
            Assert.Equal(new[] { "ada" }, Names(table));
            Assert.Equal("1 of 3 people shown, filtered by the search", table.StatusText);

            table.Columns[2].IsVisible = false;
            table.Refresh();
            Assert.Empty(Names(table));
        }

        [Fact]
        public void CopyGivesTabsAndLineBreaksOfTheShownColumns()
        {
            TableModel table = Table();
            table.Columns[0].IsVisible = false;

            Assert.Equal("Cleo\tNorth\r\nada\tSouth", table.Copy(new TableRange(0, 0, 1, 1)));
        }

        [Fact]
        public void PasteWritesFromTheCellOnAndAddsRowsPastTheEnd()
        {
            TableModel table = Table();

            TableRange written = table.Paste(2, 1, "Dora\tEast\tleft out\nEve\tWest\n");

            Assert.Equal(new TableRange(2, 1, 3, 2), written);
            Assert.Equal(new[] { "Cleo", "ada", "Dora", "Eve" }, Names(table));
            Assert.Equal("East", table.VisibleRows[2].Cells[2].Text);
            Assert.Equal(4, table.Rows.Count);
        }

        [Fact]
        public void ClearEmptiesTheBlock()
        {
            TableModel table = Table();

            table.Clear(new TableRange(0, 1, 1, 2));

            Assert.Equal(new[] { "10", "", "" }, table.VisibleRows[0].Cells.Select(cell => cell.Text));
            Assert.Equal("Ben", table.VisibleRows[2].Cells[1].Text);
        }

        [Fact]
        public void TickedRowsAreCountedAndRemoved()
        {
            TableModel table = Table();

            table.VisibleRows[0].IsChecked = true;
            Assert.Equal("1 selected", table.CheckedText);
            Assert.Null(table.AllChecked);

            table.CheckAll(true);
            Assert.True(table.AllChecked);

            table.VisibleRows[1].IsChecked = false;
            table.RemoveChecked();
            Assert.Equal(new[] { "ada" }, Names(table));
            Assert.Equal("1 person", table.StatusText);
            Assert.False(table.HasChecked);
        }

        [Fact]
        public void RowsTickedInOneGoAreCountedOnce()
        {
            TableModel table = Table();
            int counted = 0;
            table.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TableModel.CheckedText)) counted++; };

            table.SetChecked(table.VisibleRows.Select(row => (row, true)));

            Assert.Equal(1, counted);
            Assert.True(table.AllChecked);
            Assert.Equal($"{table.VisibleRows.Count} selected", table.CheckedText);
        }

        [Fact]
        public void TheNextProblemWrapsRoundInBothDirections()
        {
            TableModel table = Table();
            table.VisibleRows[0].Cells[2].Mark(CellSeverity.Warning, "w");
            table.VisibleRows[2].Cells[0].Mark(CellSeverity.Error, "e");

            Assert.Equal((2, 0), table.NextProblem(0, 2, backwards: false));
            Assert.Equal((0, 2), table.NextProblem(2, 0, backwards: false));
            Assert.Equal((2, 0), table.NextProblem(0, 2, backwards: true));
        }

        [Fact]
        public void GroupedRowsSitTogetherInTheOrderOfTheirValue()
        {
            TableModel table = Table();
            table.Sort(table.Columns[1], TableSortDirection.Ascending);

            table.GroupColumn = table.Columns[2];

            Assert.Equal(new[] { "North", "South" }, table.Groups.Select(group => group.Key));
            Assert.Equal(new[] { "Ben", "Cleo", "ada" }, Names(table));
            Assert.Equal(new[] { 0, 2 }, table.Groups.Select(group => group.Start));
            Assert.Equal(new[] { "Ben", "Cleo" }, table.Groups[0].Rows.Select(row => row.Cells[1].Text));

            table.GroupColumn = null;
            Assert.Empty(table.Groups);
            Assert.Equal(new[] { "ada", "Ben", "Cleo" }, Names(table));
        }

        [Fact]
        public void NewColumnsEndTheGrouping()
        {
            TableModel table = Table();
            table.GroupColumn = table.Columns[2];

            table.SetColumns(new[] { new TableColumn("Id", 0, 1) });

            Assert.Null(table.GroupColumn);
            Assert.Empty(table.Groups);
        }

        [Fact]
        public void AReadOnlyColumnIsNeitherPastedOverNorCleared()
        {
            var table = new TableModel("row", "rows", () => new TableRow(new[] { "", "" }));
            table.SetColumns(new[] { new TableColumn("Name", 0, 1), new TableColumn("Count", 1, 1, isReadOnly: true) });
            table.SetRows(new[] { new TableRow(new[] { "a", "3" }) });

            table.Paste(0, 0, "b\t9");
            Assert.Equal(new[] { "b", "3" }, table.Rows[0].Cells.Select(cell => cell.Text));

            table.Clear(new TableRange(0, 0, 0, 1));
            Assert.Equal(new[] { "", "3" }, table.Rows[0].Cells.Select(cell => cell.Text));
        }

        [Fact]
        public void APasteWithALastRowAddsNoRows()
        {
            TableModel table = Table();

            table.Paste(1, 0, "7\n8\n9", lastRow: 1);

            Assert.Equal(3, table.Rows.Count);
            Assert.Equal("7", table.VisibleRows[1].Cells[0].Text);
            Assert.Equal("1", table.VisibleRows[2].Cells[0].Text);
        }

        // a typed cell, a paste, a clear, an added row and a removal are one change each; a load is none
        [Fact]
        public void EveryChangeOfTheUserIsEditedOnce()
        {
            TableModel table = Table();
            int edits = 0;
            table.Edited += () => edits++;

            table.Rows[0].Cells[1].Text = "Clea";
            Assert.Equal(1, edits);

            table.Paste(0, 0, "1\tA\n2\tB\n3\tC\n4\tD");
            Assert.Equal(2, edits);
            Assert.Equal(4, table.Rows.Count);

            table.Clear(new TableRange(0, 0, 1, 2));
            table.AddRow();
            table.Rows[0].IsChecked = true;
            table.RemoveChecked();
            Assert.Equal(5, edits);

            table.ReplaceRows(new[] { new TableRow(new[] { "1", "x", "y" }) });
            Assert.Equal(5, edits);
        }

        // the search stays when the rows come back from an undo
        [Fact]
        public void ReplacedRowsKeepTheSearch()
        {
            TableModel table = Table();
            table.SearchText = "north";

            table.ReplaceRows(new[] { new TableRow(new[] { "1", "Ben", "North" }), new TableRow(new[] { "2", "Ada", "South" }) });

            Assert.Equal("north", table.SearchText);
            Assert.Equal(new[] { "Ben" }, Names(table));
        }

        [Fact]
        public void RowsStartSortedByTheFirstColumn()
        {
            var table = new TableModel("person", "people", () => new TableRow(new[] { "", "", "" }));
            table.SetColumns(new[] { new TableColumn("Id", 0, 1), new TableColumn("Name", 1, 2), new TableColumn("Team", 2, 1) });
            table.SetRows(new[] { new TableRow(new[] { "10", "Cleo", "North" }), new TableRow(new[] { "2", "ada", "South" }), new TableRow(new[] { "1", "Ben", "North" }) });

            Assert.Equal(TableSortDirection.Ascending, table.Columns[0].SortDirection);
            Assert.Equal(new[] { "Ben", "ada", "Cleo" }, Names(table));
        }

        [Fact]
        public void ASortStaysWhenTheColumnsComeAgain()
        {
            TableModel table = Table();
            table.Sort(table.Columns[1], TableSortDirection.Descending);

            table.SetColumns(new[] { new TableColumn("Id", 0, 1), new TableColumn("Name", 1, 2), new TableColumn("Team", 2, 1) });

            Assert.Equal(TableSortDirection.None, table.Columns[0].SortDirection);
            Assert.Equal(TableSortDirection.Descending, table.Columns[1].SortDirection);
        }

        [Fact]
        public void DuplicatesCopyTheTickedRowsAsOneChange()
        {
            int next = 11;
            var table = new TableModel("person", "people", () => new TableRow(new[] { (next++).ToString(), "", "" }));
            table.SetColumns(new[] { new TableColumn("Id", 0, 1), new TableColumn("Name", 1, 2), new TableColumn("Team", 2, 1) });
            table.SetRows(new[] { new TableRow(new[] { "10", "Cleo", "North" }), new TableRow(new[] { "2", "ada", "South" }) });
            int edits = 0;
            table.Edited += () => edits++;
            table.Rows[0].IsChecked = true;

            table.DuplicateChecked();

            Assert.Equal(1, edits);
            Assert.Equal(new[] { "11", "Cleo", "North" }, table.Rows[2].Cells.Select(cell => cell.Text));
            Assert.False(table.Rows[0].IsChecked);
            Assert.True(table.Rows[2].IsChecked);
        }

        [Fact]
        public void WeightsAreSetTogetherAndAnnouncedOnce()
        {
            var table = new TableModel("person", "people", () => new TableRow(new[] { "", "", "" }));
            TableColumn id = new("Id", 0, 0.6, fitsContent: true), name = new("Name", 1, 2), team = new("Team", 2, 1);
            table.SetColumns(new[] { id, name, team });
            var seen = new List<double>();
            table.WidthsChanged += () => seen.AddRange(new[] { name.Weight, team.Weight });

            table.SetWeights(new Dictionary<TableColumn, double> { [name] = 1.5, [team] = 1.5 });

            Assert.Equal(new[] { 1.5, 1.5 }, seen);
            Assert.Equal(0.6, id.Weight);
        }
    }
}
