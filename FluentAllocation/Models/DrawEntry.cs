namespace FluentAllocation.Models
{
    // what came of one step of a run
    public enum DrawOutcome
    {
        Granted, // the wish had a seat, no draw needed
        Full, // no seat was left when it was their turn
        Drawn, // more applied than there were seats, and they were drawn
        NotDrawn, // more applied than there were seats, and they were not drawn
        FreeSeat // a seat left over, drawn for someone whose wishes gave them too little
    }

    // one line of the record of a run, in the order it happened:
    // in which round a participant tried which wish, and what came of it
    // - Round: from 1; in rank by rank the priority that was filled
    // - Rank: the place of the wish, from 0; null for a free seat
    // - Applicants and Seats: how many put the option on that priority and the seats it had left (rank by rank only)
    public sealed record DrawEntry(int Round, Participant Participant, int? Rank, Option Option, DrawOutcome Outcome, int Applicants = 0, int Seats = 0);
}
