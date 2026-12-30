using System.Collections.Generic;
using System.Linq;
using FluentAllocation.Engines;

namespace FluentAllocation.ViewModels
{
    // a seat of an option in a picture of the example
    public enum SeatState
    {
        Free,
        Taken, // taken in a turn before
        TakenNow, // taken in this turn, for a wish
        FreeSeatNow // taken in this turn, drawn as a free seat
    }

    public sealed record ExampleOption(string Name, string ShortName, IReadOnlyList<SeatState> Seats);

    public sealed record ExampleWishes(string Name, string First, string Second);

    public sealed record ExampleNumber(string Name, string Number);

    // one turn of the lottery number procedure: the wishes tried, and the seats of every option after it
    public sealed record ExampleTurn(string Number, string Name, IReadOnlyList<ReasonLine> Wishes, IReadOnlyList<ExampleOption> Seats);

    // one round of the rank by rank procedure: per option who wanted it, and what came of it
    public sealed record ExampleRound(string Name, string Detail, IReadOnlyList<ExampleCell> Cells);

    // who wanted one option in one round, and in a few words what decided ("2 for 1 seat: a draw")
    public sealed record ExampleCell(IReadOnlyList<ReasonLine> Candidates, string Note);

    public sealed record ExampleOutcome(string Name, string Number, IReadOnlyList<ReasonLine> Wishes);

    // the made-up example of the page that explains the allocation: five participants, four weeks with five seats,
    // one option each, chosen so the two procedures end apart
    //
    // written out by hand, as the engine would run it with these draws: the lottery numbers of the one procedure,
    // the two draws of round 1 and the order of the free seats of the other
    public static class ExplainExample
    {
        private static readonly string[] Weeks = ["Week 28", "Week 29", "Week 30", "Week 31"];
        private static readonly int[] Capacity = [1, 1, 2, 1];

        public static IReadOnlyList<ExampleOption> Options { get; } = SeatsAfter(0);

        public static IReadOnlyList<ExampleWishes> Wishes { get; } =
        [
            new("Avery", "Week 29", "Week 28"),
            new("Casey", "Week 28", "Week 29"),
            new("Lane", "Week 29", "Week 30"),
            new("Parker", "Week 30", "Week 31"),
            new("Robin", "Week 28", "Week 29")
        ];


        // === lottery number ===

        // in the order of the list, and in the order of the numbers
        public static IReadOnlyList<ExampleNumber> Numbers { get; } = [new("Avery", "5"), new("Casey", "1"), new("Lane", "3"), new("Parker", "4"), new("Robin", "2")];

        public static IReadOnlyList<ExampleNumber> Order { get; } = [.. Numbers.OrderBy(number => number.Number)];

        // the seats fill in the order 28, 29, 30, 30, 31, one per turn
        public static IReadOnlyList<ExampleTurn> Turns { get; } =
        [
            new("1", "Casey", [Granted(1, 0)], SeatsAfter(1)),
            new("2", "Robin", [Full(1, 0), Granted(2, 1)], SeatsAfter(2)),
            new("3", "Lane", [Full(1, 1), Granted(2, 2)], SeatsAfter(3)),
            new("4", "Parker", [Granted(1, 2)], SeatsAfter(4)),
            new("5", "Avery", [Full(1, 1), Full(2, 0), FreeSeat(3)], SeatsAfter(5, freeSeat: true))
        ];

        public static IReadOnlyList<ExampleOutcome> LotteryResult { get; } =
        [
            new("Avery", "5", [Full(1, 1), Full(2, 0), FreeSeat(3)]),
            new("Casey", "1", [Granted(1, 0)]),
            new("Lane", "3", [Full(1, 1), Granted(2, 2)]),
            new("Parker", "4", [Granted(1, 2)]),
            new("Robin", "2", [Full(1, 0), Granted(2, 1)])
        ];

        public static IReadOnlyList<ChoicePart> LotteryChoices { get; } =
            [new("1st choice", 2, 0), new("2nd choice", 2, 1), new("Free seat", 1, ChoicePart.FreeSeat)];


        // === rank by rank ===

        private static readonly ExampleCell Nobody = new([], string.Empty);

        public static IReadOnlyList<ExampleRound> Rounds { get; } =
        [
            new("Round 1", "1st wishes",
            [
                new([Wants("Casey", ReasonKind.Granted, "drawn"), Wants("Robin", ReasonKind.Missed, "not drawn")], "2 for 1 seat: a draw"),
                new([Wants("Lane", ReasonKind.Granted, "drawn"), Wants("Avery", ReasonKind.Missed, "not drawn")], "2 for 1 seat: a draw"),
                new([Wants("Parker", ReasonKind.Granted, "granted")], "1 for 2 seats"),
                Nobody
            ]),
            new("Round 2", "2nd wishes",
            [
                new([Wants("Avery", ReasonKind.Missed, "full")], "full"),
                new([Wants("Robin", ReasonKind.Missed, "full")], "full"),
                Nobody,
                Nobody
            ]),
            new("Free seats", "what is left",
            [
                Nobody,
                Nobody,
                new([Wants("Robin", ReasonKind.FreeSeat, "free seat")], string.Empty),
                new([Wants("Avery", ReasonKind.FreeSeat, "free seat")], string.Empty)
            ])
        ];

        public static IReadOnlyList<ExampleOutcome> RankResult { get; } =
        [
            new("Avery", string.Empty, [Full(1, 1), Full(2, 0), FreeSeat(3)]),
            new("Casey", string.Empty, [Granted(1, 0)]),
            new("Lane", string.Empty, [Granted(1, 1)]),
            new("Parker", string.Empty, [Granted(1, 2)]),
            new("Robin", string.Empty, [Full(1, 0), Full(2, 1), FreeSeat(2)])
        ];

        public static IReadOnlyList<ChoicePart> RankChoices { get; } =
            [new("1st choice", 3, 0), new("2nd choice", 0, 1), new("Free seat", 2, ChoicePart.FreeSeat)];


        // === private helpers ===

        private static ReasonLine Granted(int rank, int week) => new($"{Ordinal(rank)} {Weeks[week]}", "granted", rank.ToString(), Weeks[week], ReasonKind.Granted);

        private static ReasonLine Full(int rank, int week) => new($"{Ordinal(rank)} {Weeks[week]}", "full", rank.ToString(), Weeks[week], ReasonKind.Missed);

        private static ReasonLine FreeSeat(int week) => new(Weeks[week], "free seat", string.Empty, Weeks[week], ReasonKind.FreeSeat);

        private static ReasonLine Wants(string name, ReasonKind kind, string status) => new(name, status, string.Empty, name, kind);

        private static string Ordinal(int rank) => rank == 1 ? "1st" : "2nd";

        // the seats of every week after so many turns; the last one taken is the one of this turn
        private static List<ExampleOption> SeatsAfter(int turns, bool freeSeat = false)
        {
            var options = new List<ExampleOption>();
            int seat = 0;
            for (int week = 0; week < Weeks.Length; week++)
            {
                var seats = new List<SeatState>();
                for (int index = 0; index < Capacity[week]; index++, seat++)
                {
                    seats.Add(seat >= turns ? SeatState.Free : seat < turns - 1 ? SeatState.Taken : freeSeat ? SeatState.FreeSeatNow : SeatState.TakenNow);
                }
                options.Add(new ExampleOption(Weeks[week], Weeks[week][5..], seats));
            }
            return options;
        }
    }
}
