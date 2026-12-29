namespace FluentAllocation.Models
{
    public enum DrawOutcome
    {
        Granted, // the wish had a seat, no draw needed
        Full, // no seat was left when it was their turn
        Drawn, // more applied than there were seats, and they were drawn
        NotDrawn, // more applied than there were seats, and they were not drawn
        FreeSeat // a seat drawn for someone whose wishes were all full
    }

    // one line of the record of a run, in the order it happened: in which round a participant tried which wish, and
    // what came of it; Applicants and Seats only where a draw over an option decided (rank by rank)
    public sealed record DrawEntry(int Round, Participant Participant, int? Rank, Option Option, DrawOutcome Outcome, int Applicants = 0, int Seats = 0);
}
