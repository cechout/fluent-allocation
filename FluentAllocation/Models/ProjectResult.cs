using System.Collections.Generic;
using System.Linq;

namespace FluentAllocation.Models
{
    // the last run as the project keeps it:
    // by Id, so it outlives an edit of the data
    // - DataChanged: the participants or the options were edited since
    // - Seed: the seed the run drew with
    // - LotteryNumbers: the drawn order by Id (none for rank by rank)
    // - Pinned: the options set by hand that the run reserved before it drew
    // - ByHand: the options set by hand after it
    // (Pinned and ByHand each by participant Id and replacing all their options)
    public sealed record ProjectResult(IReadOnlyDictionary<int, IReadOnlyList<int>> Assignments, IReadOnlyList<int> Unallocated, bool DataChanged = false, int? Seed = null, IReadOnlyDictionary<int, int>? LotteryNumbers = null)
    {
        public IReadOnlyDictionary<int, IReadOnlyList<int>> Pinned { get; init; } = new Dictionary<int, IReadOnlyList<int>>();

        public IReadOnlyDictionary<int, IReadOnlyList<int>> ByHand { get; init; } = new Dictionary<int, IReadOnlyList<int>>();

        public static ProjectResult From(AllocationResult result, int? seed = null, IReadOnlyDictionary<int, IReadOnlyList<int>>? pinned = null)
        {
            return new ProjectResult(
                result.Assignments.ToDictionary(pair => pair.Key.Id, pair => (IReadOnlyList<int>)pair.Value.Select(option => option.Id).ToList()),
                result.Unallocated.Select(participant => participant.Id).ToList(),
                Seed: seed,
                LotteryNumbers: result.LotteryNumbers?.ToDictionary(pair => pair.Key.Id, pair => pair.Value))
            {
                Pinned = pinned ?? new Dictionary<int, IReadOnlyList<int>>()
            };
        }

        // the options a participant has now: set by hand, else as the run gave them
        public IReadOnlyList<int> Current(int participant) => ByHand.TryGetValue(participant, out IReadOnlyList<int>? hand) ? hand
            : Assignments.TryGetValue(participant, out IReadOnlyList<int>? drawn) ? drawn : [];

        // the options of a participant that were set by hand rather than drawn:
        // all of a pinned one, else those not among the drawn ones:
        // drawn 1, then set by hand to 1 and 2 → 2
        public IReadOnlyList<int> SetByHand(int participant)
        {
            IReadOnlyList<int> current = Current(participant);
            if (Pinned.ContainsKey(participant) && !ByHand.ContainsKey(participant)) return current;
            if (!ByHand.ContainsKey(participant)) return [];
            IReadOnlyList<int> drawn = Pinned.ContainsKey(participant) ? [] : Assignments.TryGetValue(participant, out IReadOnlyList<int>? given) ? given : [];
            return [.. current.Where(id => !drawn.Contains(id))];
        }

        // every participant with an option set by hand, and those options, for a run that keeps them
        public IReadOnlyDictionary<int, IReadOnlyList<int>> HandSet()
        {
            return Assignments.Keys.Concat(ByHand.Keys).Distinct()
                .Where(participant => SetByHand(participant).Count > 0)
                .ToDictionary(participant => participant, Current);
        }

        // the options of the participants given, set by hand; a list that is what the run gave drops the mark again
        public ProjectResult WithHand(IReadOnlyDictionary<int, IReadOnlyList<int>> changes)
        {
            var hand = new Dictionary<int, IReadOnlyList<int>>(ByHand);
            foreach ((int participant, IReadOnlyList<int> options) in changes)
            {
                bool drawn = Assignments.TryGetValue(participant, out IReadOnlyList<int>? given) && given.SequenceEqual(options);
                if (drawn) hand.Remove(participant);
                else hand[participant] = options;
            }
            return this with { ByHand = hand };
        }

        // the participants given back to what the run gave them
        public ProjectResult WithoutHand(IEnumerable<int> participants)
        {
            var hand = new Dictionary<int, IReadOnlyList<int>>(ByHand);
            foreach (int participant in participants) hand.Remove(participant);
            return this with { ByHand = hand };
        }

        // the result over the data as it is now, with the options set by hand:
        // a participant or an option the run did not know gets nothing, one that is gone is left out
        public AllocationResult For(AllocationInput input, int needed) => WithHandOver(Drawn(input), input, needed);

        // a run over the same data (the one read back, or the one run again with its seed) with the options set by
        // hand over it;
        // whoever has fewer options than needed is short
        public AllocationResult WithHandOver(AllocationResult run, AllocationInput input, int needed)
        {
            if (ByHand.Count == 0) return run;
            Dictionary<int, Option> options = input.Options.ToDictionary(option => option.Id);
            var assignments = run.Assignments.ToDictionary(pair => pair.Key, pair => ByHand.TryGetValue(pair.Key.Id, out IReadOnlyList<int>? hand)
                ? (IReadOnlyList<Option>)hand.Where(options.ContainsKey).Select(id => options[id]).ToList()
                : pair.Value);
            HashSet<Participant> wasShort = [.. run.Unallocated];
            List<Participant> unallocated = [.. input.Participants.Where(participant => ByHand.ContainsKey(participant.Id)
                ? assignments[participant].Count < needed
                : wasShort.Contains(participant))];
            return new AllocationResult(assignments, unallocated, run.LotteryNumbers, run.Record);
        }

        // the result of the run alone over the data as it is now
        public AllocationResult Drawn(AllocationInput input)
        {
            Dictionary<int, Option> options = input.Options.ToDictionary(option => option.Id);
            HashSet<int> unallocated = [.. Unallocated];

            var assignments = input.Participants.ToDictionary(
                participant => participant,
                participant => (IReadOnlyList<Option>)(Assignments.TryGetValue(participant.Id, out IReadOnlyList<int>? ids)
                    ? ids.Where(options.ContainsKey).Select(id => options[id]).ToList()
                    : []));

            Dictionary<Participant, int>? lotteryNumbers = LotteryNumbers == null ? null : input.Participants
                .Where(participant => LotteryNumbers.ContainsKey(participant.Id))
                .ToDictionary(participant => participant, participant => LotteryNumbers[participant.Id]);

            return new AllocationResult(assignments, input.Participants.Where(participant => unallocated.Contains(participant.Id)).ToList(), lotteryNumbers);
        }
    }
}
