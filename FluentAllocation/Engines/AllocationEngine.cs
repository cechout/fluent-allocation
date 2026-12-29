using System;
using System.Collections.Generic;
using System.Linq;
using FluentAllocation.Models;

namespace FluentAllocation.Engines
{
    // the allocation, by one of two procedures (AllocationProcedure), then optionally the free seats
    //
    // only the first WishesThatCount wishes of a participant count; whoever still lacks options at the end is
    // unallocated
    public static class AllocationEngine
    {
        // random is handed in, so a test can seed it
        public static AllocationResult Allocate(AllocationInput input, AllocationRules rules, Random random)
        {
            var run = new Run(input, rules);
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
                order = Shuffled(input.Participants.Where(run.StillNeeds).ToList(), random);
            }

            if (rules.FillFreeSeats) run.FillFreeSeats(order, random);

            List<Participant> unallocated = input.Participants.Where(run.StillNeeds).ToList();

            return new AllocationResult(
                run.Assignments.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<Option>)pair.Value),
                unallocated,
                lotteryNumbers,
                run.Record);
        }


        // === one run ===

        private sealed class Run
        {
            private readonly AllocationInput _input;
            private readonly AllocationRules _rules;
            private readonly Dictionary<Option, int> _seatsLeft;
            private readonly Dictionary<int, Option> _optionsById;

            public Run(AllocationInput input, AllocationRules rules)
            {
                _input = input;
                _rules = rules;
                _seatsLeft = input.Options.ToDictionary(option => option, option => option.Capacity);
                _optionsById = input.Options.ToDictionary(option => option.Id);
                Assignments = input.Participants.ToDictionary(participant => participant, _ => new List<Option>());
            }

            public Dictionary<Participant, List<Option>> Assignments { get; }

            public List<DrawEntry> Record { get; } = [];

            public bool StillNeeds(Participant participant) => Assignments[participant].Count < _rules.OptionsPerParticipant;

            // in rounds of one option each, the order reversed every round (snake), so the first number does not
            // take every top seat when everyone needs several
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
                            if (_seatsLeft[option] == 0)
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

            // per priority every option in ascending id order takes the participants who still need an option and
            // put it on that priority, and a draw decides wherever they do not all fit
            public void RankByRank(Random random)
            {
                List<Option> optionsById = _input.Options.OrderBy(option => option.Id).ToList();

                for (int rank = 0; rank < _rules.WishesThatCount; rank++)
                {
                    foreach (Option option in optionsById)
                    {
                        if (!_input.Participants.Any(StillNeeds)) return;

                        List<Participant> candidates = _input.Participants
                            .Where(participant => StillNeeds(participant)
                                && rank < participant.Priorities.Count
                                && participant.Priorities[rank] == option.Id
                                && !Assignments[participant].Contains(option))
                            .ToList();

                        // a full option takes nobody; it draws no number from the random, so seeded runs stay as before
                        int seats = _seatsLeft[option];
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

            // in the same snake order, each participant still in need draws one free seat per round, every free
            // seat equally likely, until nobody needs one or no seat is left that they could take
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

        private static IEnumerable<Participant> Snake(IReadOnlyList<Participant> order, int round)
        {
            return round % 2 == 0 ? order : order.Reverse();
        }
    }
}
