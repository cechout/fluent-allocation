using System.Collections.Generic;
using System.Linq;
using FluentAllocation.ViewModels.Table;

namespace FluentAllocation.ViewModels
{
    // a participant of the example with the lottery number drawn for them
    public sealed record ExampleNumber(string Name, string Number);

    // the made-up example of the page that explains the allocation: five participants, four weeks with five seats,
    // one option each, chosen so the two procedures end apart; every picture of it is a table of the app
    //
    // written out by hand, as the engine would run it with these draws: the lottery numbers of the one procedure,
    // the two draws of round 1 and the order of the free seats of the other
    public static class ExplainExample
    {
        private static readonly string[] Names = ["Avery", "Casey", "Lane", "Parker", "Robin"];
        private static readonly string[] Weeks = ["Week 28", "Week 29", "Week 30", "Week 31"];
        private static readonly int[] Capacity = [1, 1, 2, 1];

        // the wishes of every participant as places in Weeks, the first wish first
        private static readonly int[][] Wishes = [[1, 0], [0, 1], [1, 2], [2, 3], [0, 1]];

        // the lottery number of every participant, in the order of the list
        private static readonly int[] LotteryNumbers = [5, 1, 3, 4, 2];


        // === the example ===

        public static TableModel Participants()
        {
            return Table(
                [Id(), Name(), new TableColumn("Priority 1", 2, 1, startsGroup: true), new TableColumn("Priority 2", 3, 1)],
                Names.Select((name, index) => new TableRow([(index + 1).ToString(), name, Weeks[Wishes[index][0]], Weeks[Wishes[index][1]]])));
        }

        public static TableModel Options()
        {
            return Table(
                [Id(), Name(), new TableColumn("Capacity", 2, 1, isNumber: true), new TableColumn("Seats", 3, 1)],
                Weeks.Select((week, index) => new TableRow([new TableCell((index + 1).ToString()), new TableCell(week), new TableCell(Capacity[index].ToString()), SeatsAfter(0)[index]])));
        }


        // === lottery number ===

        // in the order of the list, and in the order of the numbers
        public static IReadOnlyList<ExampleNumber> Numbers { get; } = [.. Names.Select((name, index) => new ExampleNumber(name, LotteryNumbers[index].ToString()))];

        public static IReadOnlyList<ExampleNumber> Order { get; } = [.. Numbers.OrderBy(number => number.Number)];

        // one turn per row, in the order of the numbers: the wishes tried, what came of it, and the seats of every
        // week after the turn; the seats fill in the order 28, 29, 30, 30, 31
        public static TableModel Turns()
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

            // per turn: who, the place of the wish granted (2 for a free seat), and the week they got
            (int Who, int Granted, int Week)[] turns = [(1, 0, 0), (4, 1, 1), (2, 1, 2), (3, 0, 2), (0, 2, 3)];
            return Table(columns, turns.Select((turn, index) =>
            {
                var cells = new List<TableCell> { new((index + 1).ToString()), new(Names[turn.Who]) };
                for (int rank = 0; rank < 2; rank++)
                {
                    // a wish past the one granted was never tried, so it stays plain
                    var wish = new TableCell(Weeks[Wishes[turn.Who][rank]]);
                    if (rank == turn.Granted) wish.Mark(CellSeverity.Granted, null);
                    else if (rank < turn.Granted) wish.Mark(CellSeverity.Error, null);
                    cells.Add(wish);
                }
                cells.Add(turn.Granted == 2 ? FreeSeat(turn.Week) : new TableCell(Weeks[turn.Week]));
                cells.AddRange(SeatsAfter(index + 1, freeSeat: turn.Granted == 2));
                return new TableRow(cells);
            }));
        }

        public static TableModel LotteryResult() => Result([3, 0, 2, 2, 1], [0]);

        public static IReadOnlyList<ChoicePart> LotteryChoices { get; } =
            [new("1st choice", 2, 0), new("2nd choice", 2, 1), new("Free seat", 1, ChoicePart.FreeSeat)];


        // === rank by rank ===

        // the participants in the order of the list, a column per round: the option tried in it, green when it was
        // given and red when not, and the free seat drawn at the end
        public static TableModel Rounds()
        {
            // per participant: whether the first wish was given, and the week of the free seat otherwise
            (bool First, int FreeWeek)[] rounds = [(false, 3), (true, -1), (true, -1), (true, -1), (false, 2)];
            return Table(
                [Id(), Name(), new TableColumn("Round 1", 2, 1, startsGroup: true), new TableColumn("Round 2", 3, 1), new TableColumn("Free seats", 4, 1)],
                rounds.Select((round, index) =>
                {
                    var first = new TableCell(Weeks[Wishes[index][0]]);
                    first.Mark(round.First ? CellSeverity.Granted : CellSeverity.Error, null);
                    var second = new TableCell(round.First ? string.Empty : Weeks[Wishes[index][1]]);
                    if (!round.First) second.Mark(CellSeverity.Error, null);
                    return new TableRow([new TableCell((index + 1).ToString()), new TableCell(Names[index]), first, second, round.First ? new TableCell(string.Empty) : FreeSeat(round.FreeWeek)]);
                }));
        }

        public static TableModel RankResult() => Result([3, 0, 1, 2, 2], [0, 4]);

        public static IReadOnlyList<ChoicePart> RankChoices { get; } =
            [new("1st choice", 3, 0), new("2nd choice", 0, 1), new("Free seat", 2, ChoicePart.FreeSeat)];


        // === private helpers ===

        private static TableColumn Id() => new("Id", 0, 0.6, isNumber: true, fitsContent: true);

        private static TableColumn Name() => new("Name", 1, 1.4, startsGroup: true);

        // a table that is only shown; like every table of the app it starts sorted by its first column
        private static TableModel Table(IReadOnlyList<TableColumn> columns, IEnumerable<TableRow> rows)
        {
            var table = new TableModel("row", "rows", () => new TableRow(columns.Select(_ => string.Empty))) { IsReadOnly = true };
            table.SetColumns(columns);
            table.SetRows(rows);
            return table;
        }

        // the week every participant ended in, those drawn as a free seat marked as in the result
        private static TableModel Result(int[] weeks, int[] freeSeats)
        {
            return Table(
                [Id(), Name(), new TableColumn("Allocated", 2, 1.4, startsGroup: true)],
                Names.Select((name, index) => new TableRow([new TableCell((index + 1).ToString()), new TableCell(name), freeSeats.Contains(index) ? FreeSeat(weeks[index]) : new TableCell(Weeks[weeks[index]])])));
        }

        private static TableCell FreeSeat(int week)
        {
            var cell = new TableCell(Weeks[week]) { Glyph = ResultViewModel.FreeSeatGlyph };
            cell.Mark(CellSeverity.Drawn, null);
            return cell;
        }

        // the seats of every week after so many turns; the last one taken is the one of this turn
        private static List<SeatsCell> SeatsAfter(int turns, bool freeSeat = false)
        {
            var cells = new List<SeatsCell>();
            int seat = 0;
            for (int week = 0; week < Weeks.Length; week++)
            {
                var seats = new List<SeatState>();
                for (int index = 0; index < Capacity[week]; index++, seat++)
                {
                    seats.Add(seat >= turns ? SeatState.Free : seat < turns - 1 ? SeatState.Taken : freeSeat ? SeatState.FreeSeatNow : SeatState.TakenNow);
                }
                cells.Add(new SeatsCell(seats));
            }
            return cells;
        }
    }
}
