using System;
using System.Collections.Generic;
using System.Linq;
using FluentAllocation.Models;

namespace FluentAllocation.Engines
{
    // the allocation:
    // gives every participant their options by one of two procedures (AllocationProcedure), then the free seats
    // where the rules ask for them
    //
    // only the first WishesThatCount wishes of a participant count;
    // whoever still lacks options at the end is unallocated
    //
    // pinned participants (options set by hand that a new run keeps):
    // - have their options before anything is drawn and take part in nothing
    // - still get a lottery number, so the others draw as without them
    public static class AllocationEngine
    {
        // === public api ===

        // runs the allocation over input: who got what, who is still short, the lottery numbers and the record
        // (random is handed in, so a test can seed it)
        // (pinned: the options set by hand that the run keeps, by participant Id)
        public static AllocationResult Allocate(AllocationInput input, AllocationRules rules, Random random, IReadOnlyDictionary<int, IReadOnlyList<int>>? pinned = null)
        {
            var run = new Run(input, rules, pinned);
            IReadOnlyList<Participant> order;
            Dictionary<Participant, int>? lotteryNumbers = null;

            if (rules.Procedure == AllocationProcedure.LotteryNumber)
            {
                order = Shuffled(input.Participants, random);
                lotteryNumbers = order.Select((participant, index) => (participant, index)).ToDictionary(pair => pair.participant, pair => pair.index + 1);
                run.ByLotteryNumber(order);
            }
            else
            {
                run.RankByRank(random);

                // the order the free seats go in: whoever still needs an option, shuffled
                order = Shuffled(input.Participants.Where(run.StillNeeds).ToList(), random);
            }

            if (rules.FillFreeSeats) run.FillFreeSeats(order, random);

            List<Participant> unallocated = input.Participants.Where(run.IsShort).ToList();

            return new AllocationResult(
                run.Assignments.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<Option>)pair.Value),
                unallocated,
                lotteryNumbers,
                run.Record);
        }


        // === one run ===

        // the state of one run: the seats every option has left, what every participant holds, and the record
        private sealed class Run
        {
            private readonly AllocationInput _input;
            private readonly AllocationRules _rules;
            private readonly Dictionary<Option, int> _seatsLeft;
            private readonly Dictionary<int, Option> _optionsById;

            public Run(AllocationInput input, AllocationRules rules, IReadOnlyDictionary<int, IReadOnlyList<int>>? pinned)
            {
                _input = input;
                _rules = rules;
                _seatsLeft = input.Options.ToDictionary(option => option, option => option.Capacity);
                _optionsById = input.Options.ToDictionary(option => option.Id);
                Assignments = input.Participants.ToDictionary(participant => participant, _ => new List<Option>());

                // the seats set by hand go first; an option they fill past its capacity takes nobody else
                foreach (Participant participant in input.Participants)
                {
                    if (pinned == null || !pinned.TryGetValue(participant.Id, out IReadOnlyList<int>? options)) continue;
                    _pinned.Add(participant);
                    foreach (int id in options)
                    {
                        if (_optionsById.TryGetValue(id, out Option? option)) Give(participant, option);
                    }
                }
            }

            private readonly HashSet<Participant> _pinned = []; // the participants whose options were set by hand

            public Dictionary<Participant, List<Option>> Assignments { get; }

            public List<DrawEntry> Record { get; } = [];

            // a pinned participant keeps what was set by hand, also when it is fewer options than needed
            public bool StillNeeds(Participant participant) => !_pinned.Contains(participant) && Assignments[participant].Count < _rules.OptionsPerParticipant;

            // has fewer options than needed, pinned or not
            public bool IsShort(Participant participant) => Assignments[participant].Count < _rules.OptionsPerParticipant;

            // gives the options in rounds of one option each, in the order of the lottery numbers;
            // in their turn a participant gets the first of their wishes that still has a seat:
            // two participants wish Art (1 seat), then Music (1 seat):
            // lottery number 1 → Art
            // lottery number 2 → Music, since Art is full
            //
            // the order is reversed every round (snake), so the first number does not take every top seat when
            // everyone needs several:
            // round 1 → 1, 2, 3
            // round 2 → 3, 2, 1
            public void ByLotteryNumber(IReadOnlyList<Participant> order)
            {
                for (int round = 0; round < _rules.OptionsPerParticipant; round++)
                {
                    foreach (Participant participant in Snake(order, round))
                    {
                        if (!StillNeeds(participant)) continue;

                        // the wishes in order, each full one recorded on the way to the first with a seat
                        List<Option> wishes = [.. participant.Priorities.Take(_rules.WishesThatCount).Select(id => _optionsById[id])];
                        for (int rank = 0; rank < wishes.Count; rank++)
                        {
                            Option option = wishes[rank];
                            if (Assignments[participant].Contains(option)) continue;
                            if (_seatsLeft[option] <= 0)
                            {
                                Record.Add(new DrawEntry(round + 1, participant, rank, option, DrawOutcome.Full));
                                continue;
                            }
                            Record.Add(new DrawEntry(round + 1, participant, rank, option, DrawOutcome.Granted));
                            Give(participant, option);
                            break;
                        }
                    }
                }
            }

            // fills one priority after the other:
            // per priority every option in ascending id order takes the participants who still need an option and
            // put it on that priority;
            // a draw decides wherever they do not all fit:
            // an option with 1 seat is the first wish of 2 → one is drawn, the other goes on to their second wish
            public void RankByRank(Random random)
            {
                List<Option> sortedOptions = _input.Options.OrderBy(option => option.Id).ToList();

                for (int rank = 0; rank < _rules.WishesThatCount; rank++)
                {
                    foreach (Option option in sortedOptions)
                    {
                        if (!_input.Participants.Any(StillNeeds)) return;

                        List<Participant> candidates = _input.Participants
                            .Where(participant => StillNeeds(participant)
                                && rank < participant.Priorities.Count
                                && participant.Priorities[rank] == option.Id
                                && !Assignments[participant].Contains(option))
                            .ToList();

                        // a full option takes nobody; it draws no number from the random, so seeded runs stay as before
                        int seats = Math.Max(0, _seatsLeft[option]);
                        if (seats == 0)
                        {
                            foreach (Participant participant in candidates) Record.Add(new DrawEntry(rank + 1, participant, rank, option, DrawOutcome.Full, candidates.Count, 0));
                            continue;
                        }

                        List<Participant> winners = candidates.Count > seats ? Draw(candidates, seats, random) : candidates;
                        bool drawn = candidates.Count > seats;
                        foreach (Participant participant in candidates)
                        {
                            DrawOutcome outcome = !drawn ? DrawOutcome.Granted : winners.Contains(participant) ? DrawOutcome.Drawn : DrawOutcome.NotDrawn;
                            Record.Add(new DrawEntry(rank + 1, participant, rank, option, outcome, candidates.Count, seats));
                        }

                        foreach (Participant participant in winners) Give(participant, option);
                    }
                }
            }

            // gives the seats left over, in the same snake order:
            // each participant still in need draws one free seat per round, until nobody needs one or no seat is
            // left that they could take;
            // every free seat is equally likely, so an option is drawn by the seats it has left:
            // 1 seat left in Art, 3 in Music → Art 1 in 4, Music 3 in 4
            // (an option the participant already has is left out of their draw)
            public void FillFreeSeats(IReadOnlyList<Participant> order, Random random)
            {
                for (int round = 0; ; round++)
                {
                    bool gaveAny = false;

                    foreach (Participant participant in Snake(order, round))
                    {
                        if (!StillNeeds(participant)) continue;

                        List<Option> free = _input.Options
                            .Where(option => _seatsLeft[option] > 0 && !Assignments[participant].Contains(option))
                            .ToList();
                        if (free.Count == 0) continue;

                        int seat = random.Next(free.Sum(option => _seatsLeft[option]));
                        Option drawn = free.First(option => (seat -= _seatsLeft[option]) < 0);

                        Record.Add(new DrawEntry(round + 1, participant, null, drawn, DrawOutcome.FreeSeat));
                        Give(participant, drawn);
                        gaveAny = true;
                    }

                    if (!gaveAny) return;
                }
            }

            private void Give(Participant participant, Option option)
            {
                Assignments[participant].Add(option);
                _seatsLeft[option]--;
            }
        }


        // === private helpers ===

        // a uniform shuffle (Fisher-Yates), which leaves the source list alone
        private static List<Participant> Shuffled(IReadOnlyList<Participant> participants, Random random)
        {
            var pool = new List<Participant>(participants);

            for (int index = 0; index < pool.Count - 1; index++)
            {
                int pick = random.Next(index, pool.Count);
                (pool[index], pool[pick]) = (pool[pick], pool[index]);
            }

            return pool;
        }

        // count of them, each equally likely; a partial shuffle
        private static List<Participant> Draw(List<Participant> candidates, int count, Random random)
        {
            var pool = new List<Participant>(candidates);

            for (int index = 0; index < count; index++)
            {
                int pick = random.Next(index, pool.Count);
                (pool[index], pool[pick]) = (pool[pick], pool[index]);
            }

            return pool.GetRange(0, count);
        }

        // the order of a round: as it is in every even round, counted from 0, reversed in every odd one
        private static IEnumerable<Participant> Snake(IReadOnlyList<Participant> order, int round)
        {
            return round % 2 == 0 ? order : order.Reverse();
        }
    }
}
