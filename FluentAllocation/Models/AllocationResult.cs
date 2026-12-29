using System.Collections.Generic;

namespace FluentAllocation.Models
{
    // who got what
    public sealed class AllocationResult
    {
        public AllocationResult(IReadOnlyDictionary<Participant, IReadOnlyList<Option>> assignments, IReadOnlyList<Participant> unallocated, IReadOnlyDictionary<Participant, int>? lotteryNumbers = null, IReadOnlyList<DrawEntry>? record = null)
        {
            Assignments = assignments;
            Unallocated = unallocated;
            LotteryNumbers = lotteryNumbers;
            Record = record ?? [];
        }

        // every participant, with the options in the order they were given
        public IReadOnlyDictionary<Participant, IReadOnlyList<Option>> Assignments { get; }

        // the participants who still lack options at the end, in source order
        public IReadOnlyList<Participant> Unallocated { get; }

        // the place of every participant in the drawn order, from 1; null for rank by rank, which draws per option
        public IReadOnlyDictionary<Participant, int>? LotteryNumbers { get; }

        // every step of the run that made it, in order; empty for a result read back from a project
        public IReadOnlyList<DrawEntry> Record { get; }
    }
}
