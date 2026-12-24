namespace FluentAllocation.Models
{
    public enum AllocationProcedure
    {
        // everyone draws one number; in number order everyone gets their highest wish that still has a seat
        LotteryNumber,

        // every priority is filled completely before the next, a draw wherever an option is oversubscribed;
        // the procedure of v2.0 and before, kept so their results can be reproduced
        RankByRank
    }

    // how a run allocates
    public sealed record AllocationRules
    {
        public int PriorityCount { get; init; }
        public int OptionsPerParticipant { get; init; }
        public AllocationProcedure Procedure { get; init; } = AllocationProcedure.LotteryNumber;

        // whoever still needs an option after the last priority draws for the seats left over
        public bool FillFreeSeats { get; init; }
    }
}
