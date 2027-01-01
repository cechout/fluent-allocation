using System;

namespace FluentAllocation.Models
{
    // how the options are given:
    // - LotteryNumber: everyone draws one number; in number order everyone gets their highest wish that still has a seat
    // - RankByRank: every priority is filled completely before the next, a draw wherever an option is oversubscribed
    //   (the procedure of v2.0 and before, kept so their results can be reproduced)
    public enum AllocationProcedure
    {
        LotteryNumber,
        RankByRank
    }

    // how a run allocates
    public sealed record AllocationRules
    {
        public int PriorityCount { get; init; } // the priority columns of the participants
        public int? CountedWishes { get; init; } // how many of those wishes count in a run, from the first; null for all of them

        // CountedWishes held between 0 and PriorityCount:
        // 2 of 3 priorities → 2
        // 5 of 3 priorities → 3
        public int WishesThatCount => CountedWishes is int counted ? Math.Clamp(counted, 0, PriorityCount) : PriorityCount;

        public int OptionsPerParticipant { get; init; }
        public AllocationProcedure Procedure { get; init; } = AllocationProcedure.LotteryNumber;
        public bool FillFreeSeats { get; init; } // whoever still needs an option after the last priority draws for the seats left over
    }
}
