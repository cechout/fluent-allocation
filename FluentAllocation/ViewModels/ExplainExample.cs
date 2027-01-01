using System;
using System.Collections.Generic;
using System.Linq;
using FluentAllocation.ViewModels.Table;

namespace FluentAllocation.ViewModels
{
    // one draw cell: a participant of the example with the lottery number drawn for them
    public sealed record ExampleNumber(string Name, string Number);

    // the made-up example of the "How the Allocation Works" page:
    // - five participants and four weeks with six seats, one option each, chosen so the two procedures end apart
    // - every picture of it is a table of the app, section by section as the page shows them
    // - each comes with the free seats or without them, and with one participant set by hand or none
    //
    // written out by hand, not run: the cells are what the engine gives with these draws, which are the lottery
    // numbers of the one procedure, and the two draws of round 1 and the order of the free seats of the other
    public static class ExplainExample
    {
        private static readonly string[] Names = ["Avery", "Casey", "Lane", "Parker", "Robin"];
        private static readonly string[] Weeks = ["Week 28", "Week 29", "Week 30", "Week 31"];
        private static readonly int[] Capacity = [1, 1, 2, 2];

        // the wishes of every participant as places in Weeks, the first wish first
        private static readonly int[][] Wishes = [[1, 0], [0, 1], [1, 2], [2, 3], [0, 1]];

        private static readonly int[] LotteryNumbers = [5, 1, 3, 4, 2]; // of every participant, in the order of Names

        // --- set by hand: who is moved after the run, and to which week ---
        private const int HandWho = 3; // Parker
        private const int HandWeek = 3; // Week 31, which still has a seat after both procedures


        // === example section ===

        // participants table
        public static TableModel Participants()
        {
            return Table(
                [Id(), Name(), new TableColumn("Priority 1", 2, 1, startsGroup: true), new TableColumn("Priority 2", 3, 1)],
                Names.Select((name, index) => new TableRow([(index + 1).ToString(), name, Weeks[Wishes[index][0]], Weeks[Wishes[index][1]]])));
        }

        // options table, every seat free
        public static TableModel Options()
        {
            SeatState[][] seats = Seats();
            return Table(
                [Id(), Name(), new TableColumn("Capacity", 2, 1, isNumber: true), new TableColumn("Seats", 3, 1)],
                Weeks.Select((week, index) => new TableRow([new TableCell((index + 1).ToString()), new TableCell(week), new TableCell(Capacity[index].ToString()), new SeatsCell([.. seats[index]])])));
        }


        // === lottery number section ===

        // lottery list: the draw cells in the order of Names
        public static IReadOnlyList<ExampleNumber> Numbers { get; } = [.. Names.Select((name, index) => new ExampleNumber(name, LotteryNumbers[index].ToString()))];

        // lottery order: the same draw cells in the order of their lottery numbers
        public static IReadOnlyList<ExampleNumber> Order { get; } = [.. Numbers.OrderBy(number => number.Number)];

        // turns table: one turn per row, in the order of the lottery numbers
        // - the wishes tried, green when granted and red when full
        // - what came of it
        // - the seats of every week after the turn
        //
        // freeSeats: off, the last turn finds both wishes full and gets nothing, as the result shows it
        // byHand: a last row follows the turns; the seat in Week 30 is free again, one in Week 31 is set by hand
        public static TableModel Turns(bool freeSeats, bool byHand)
        {
            List<TableColumn> columns =
            [
                new TableColumn("Lottery number", 0, 1, isNumber: true, fitsContent: true),
                Name(),
                new TableColumn("Priority 1", 2, 1.2, startsGroup: true),
                new TableColumn("Priority 2", 3, 1.2),
                new TableColumn("Allocated", 4, 1.2, startsGroup: true)
            ];
            columns.AddRange(Weeks.Select((week, index) => new TableColumn(week, 5 + index, 1, startsGroup: index == 0)));

            // per turn: who, the place of the wish granted (2 for a free seat), and the week
            (int Who, int Granted, int Week)[] turns = [(1, 0, 0), (4, 1, 1), (2, 1, 2), (3, 0, 2), (0, 2, 3)];
            SeatState[][] seats = Seats();
            var rows = new List<TableRow>();
            for (int index = 0; index < turns.Length; index++)
            {
                (int who, int granted, int week) = turns[index];
                bool drawn = granted == 2;
                var cells = new List<TableCell> { new((index + 1).ToString()), new(Names[who]) };
                for (int rank = 0; rank < 2; rank++)
                {
                    // a wish past the one granted was never tried, so it stays plain
                    var wish = new TableCell(Weeks[Wishes[who][rank]]);
                    if (rank == granted) wish.Mark(CellSeverity.Granted, null);
                    else if (rank < granted) wish.Mark(CellSeverity.Error, "Full");
                    cells.Add(wish);
                }
                cells.Add(!drawn ? new TableCell(Weeks[week]) : freeSeats ? FreeSeat(week) : Nothing());

                // the seat of the turn before is taken like the others now, and this turn takes its own
                Settle(seats);
                if (!drawn || freeSeats) seats[week][Array.IndexOf(seats[week], SeatState.Free)] = drawn ? SeatState.FreeSeatNow : SeatState.TakenNow;
                cells.AddRange(seats.Select(taken => new SeatsCell([.. taken])));
                rows.Add(new TableRow(cells));
            }

            // after the last turn: the seat Parker had is free again, and one in the new week is set by hand
            //
            // the row has no lottery number, and the table sorts an empty cell last
            if (byHand)
            {
                Settle(seats);
                seats[Wishes[HandWho][0]][1] = SeatState.Free;
                seats[HandWeek][Array.IndexOf(seats[HandWeek], SeatState.Free)] = SeatState.ByHandNow;
                List<TableCell> cells = [new(Continued), new(Names[HandWho]), new(Weeks[Wishes[HandWho][0]]), new(Weeks[Wishes[HandWho][1]]), ByHand(HandWeek)];
                cells.AddRange(seats.Select(taken => new SeatsCell([.. taken])));
                rows.Add(new TableRow(cells));
            }
            return Table(columns, rows);
        }


        // === rank by rank section ===

        // rounds table: a round per row and a week per column
        // - who asked for the week in that round, green when they got it and red when not
        // - a round with two for one week is two lines high: a second row with no line above it, which leaves its
        //   name and its empty weeks blank
        //
        // freeSeats: a row at the end says who drew which seat left over
        // byHand: a last row shows Parker in the new week
        public static TableModel Rounds(bool freeSeats, bool byHand)
        {
            List<TableColumn> columns = [new TableColumn("Round", 0, 1, fitsContent: true)];
            columns.AddRange(Weeks.Select((week, index) => new TableColumn(week, 1 + index, 1, startsGroup: index == 0)));

            var rows = new List<TableRow>();
            rows.Add(Round("Round 1", Asked(1, true), Asked(2, true), Asked(3, true), Empty()));
            rows.Add(Round(Continued, continues: true, Asked(4, false), Asked(0, false), new TableCell(Continued), new TableCell(Continued)));
            rows.Add(Round("Round 2", Asked(0, false), Asked(4, false), Empty(), Empty()));
            if (freeSeats) rows.Add(Round("Free seats", Empty(), Empty(), Drawn(4), Drawn(0)));
            if (byHand) rows.Add(Round("By hand", Empty(), Empty(), Empty(), ByHandName()));
            return Table(columns, rows, sorted: false);
        }


        // === result section ===

        // result table, choice bar and count of the lottery number procedure
        public static TableModel LotteryResult(bool freeSeats, bool byHand) =>
            Result([3, 0, 2, byHand ? HandWeek : 2, 1], [0], freeSeats, byHand);

        // the first wish Parker had is a part of its own once it is set by hand, as in the result
        public static IReadOnlyList<ChoicePart> LotteryChoices(bool freeSeats, bool byHand) => Choices(byHand ? 1 : 2, 2, 1, freeSeats, byHand);

        public static string LotteryCount(bool freeSeats) => freeSeats ? "5 of 5 allocated" : "4 of 5 allocated";

        // result table, choice bar and count of rank by rank
        public static TableModel RankResult(bool freeSeats, bool byHand) =>
            Result([3, 0, 1, byHand ? HandWeek : 2, 2], [0, 4], freeSeats, byHand);

        public static IReadOnlyList<ChoicePart> RankChoices(bool freeSeats, bool byHand) => Choices(byHand ? 2 : 3, 0, 2, freeSeats, byHand);

        public static string RankCount(bool freeSeats) => freeSeats ? "5 of 5 allocated" : "3 of 5 allocated";


        // === difference section ===

        // difference table: the two procedures side by side, a point per row
        public static TableModel Difference()
        {
            (string Point, string Lottery, string Rank)[] points =
            [
                ("Order", "One turn each, by lottery number", "One round per rank, everyone at once"),
                ("A draw decides", "The order, once at the start", "Every option with more wishes than seats"),
                ("A second wish", "Can beat the first wish of a later number", "Never beats a first wish")
            ];
            return Table(
                [new TableColumn(string.Empty, 0, 1), new TableColumn("Lottery number", 1, 2, startsGroup: true), new TableColumn("Rank by rank", 2, 2)],
                points.Select(point => new TableRow([point.Point, point.Lottery, point.Rank])),
                sorted: false);
        }


        // === private helpers ===

        private const string Continued = "\u00A0"; // the text of a cell that shows nothing, not even the dash of an empty cell

        private static TableColumn Id() => new("Id", 0, 0.6, isNumber: true, fitsContent: true);

        private static TableColumn Name() => new("Name", 1, 1.4, startsGroup: true);

        // a table that is only shown; like every table of the app it starts sorted by its first column, unless its
        // rows are steps that stand in their own order
        private static TableModel Table(IReadOnlyList<TableColumn> columns, IEnumerable<TableRow> rows, bool sorted = true)
        {
            var table = new TableModel("row", "rows", () => new TableRow(columns.Select(_ => string.Empty))) { IsReadOnly = true };
            table.SetColumns(columns);
            if (!sorted) table.Sort(columns[0], TableSortDirection.None);
            table.SetRows(rows);
            return table;
        }

        // a result table: the week every participant ended in, marked as the Result step marks it
        //
        // weeks: the week of every participant, as a place in Weeks
        // drawn: who drew a free seat; without the free seats they got nothing
        private static TableModel Result(int[] weeks, int[] drawn, bool freeSeats, bool byHand)
        {
            return Table(
                [Id(), Name(), new TableColumn("Allocated", 2, 1.4, startsGroup: true)],
                Names.Select((name, index) => new TableRow(
                [
                    new TableCell((index + 1).ToString()),
                    new TableCell(name),
                    byHand && index == HandWho ? ByHand(weeks[index]) : !drawn.Contains(index) ? new TableCell(Weeks[weeks[index]]) : freeSeats ? FreeSeat(weeks[index]) : Nothing()
                ])));
        }

        // the parts of a choice bar: the places of a result by the wish they were granted for
        //
        // byHand: the one set by hand is a part of its own
        // freeSeats: off, those drawn as a free seat are not allocated
        private static IReadOnlyList<ChoicePart> Choices(int first, int second, int drawn, bool freeSeats, bool byHand)
        {
            List<ChoicePart> parts = [new("1st choice", first, 0), new("2nd choice", second, 1)];
            if (freeSeats) parts.Add(new("Free seat", drawn, ChoicePart.FreeSeat));
            if (byHand) parts.Add(new("By hand", 1, ChoicePart.ByHand));
            if (!freeSeats) parts.Add(new("Not allocated", drawn, ChoicePart.NotAllocated));
            return parts;
        }

        private static TableRow Round(string name, params TableCell[] weeks) => Round(name, false, weeks);

        private static TableRow Round(string name, bool continues, params TableCell[] weeks) => new([new TableCell(name), .. weeks]) { ContinuesRow = continues };

        // a cell of the rounds table: a participant who asked for a week in a round
        private static TableCell Asked(int who, bool given)
        {
            var cell = new TableCell(Names[who]);
            cell.Mark(given ? CellSeverity.Granted : CellSeverity.Error, given ? null : "Full, or not drawn");
            return cell;
        }

        // a cell of the rounds table: a participant who drew a seat left over
        private static TableCell Drawn(int who)
        {
            var cell = new TableCell(Names[who]) { Glyph = ResultViewModel.FreeSeatGlyph };
            cell.Mark(CellSeverity.Drawn, "Free seat");
            return cell;
        }

        // the week drawn as a free seat, as the result marks it
        private static TableCell FreeSeat(int week)
        {
            var cell = new TableCell(Weeks[week]) { Glyph = ResultViewModel.FreeSeatGlyph };
            cell.Mark(CellSeverity.Drawn, "Free seat");
            return cell;
        }

        // the week of the participant set by hand, as the result marks it
        private static TableCell ByHand(int week)
        {
            var cell = new TableCell(Weeks[week]) { Glyph = ResultViewModel.PencilGlyph };
            cell.Mark(CellSeverity.Marked, "Set by hand");
            return cell;
        }

        // a cell of the rounds table: the participant set by hand, in the new week
        private static TableCell ByHandName()
        {
            var cell = new TableCell(Names[HandWho]) { Glyph = ResultViewModel.PencilGlyph };
            cell.Mark(CellSeverity.Marked, "Set by hand");
            return cell;
        }

        private static TableCell Empty() => new(string.Empty);

        // the seats of every week before the lottery, all free
        private static SeatState[][] Seats() => [.. Capacity.Select(count => Enumerable.Repeat(SeatState.Free, count).ToArray())];

        // takes the frame off what the step before took, which keeps the fill of its kind
        private static void Settle(SeatState[][] seats)
        {
            foreach (SeatState[] taken in seats)
            {
                for (int seat = 0; seat < taken.Length; seat++)
                {
                    taken[seat] = taken[seat] switch
                    {
                        SeatState.TakenNow => SeatState.Taken,
                        SeatState.FreeSeatNow => SeatState.FreeSeat,
                        SeatState.ByHandNow => SeatState.ByHand,
                        _ => taken[seat]
                    };
                }
            }
        }

        // the empty cell of a participant who got nothing, as the result marks it
        private static TableCell Nothing()
        {
            var cell = new TableCell(string.Empty);
            cell.Mark(CellSeverity.Warning, "Got nothing");
            return cell;
        }
    }
}
