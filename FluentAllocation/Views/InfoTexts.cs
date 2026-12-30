namespace FluentAllocation.Views
{
    // the texts of the info buttons: a lead line, then one "Term - explanation" line each, no period at a line end
    public static class InfoTexts
    {
        // === lottery step ===

        public static string SeatsNeeded { get; } =
            "The seats of all options against what the participants need, before anything is drawn\n" +
            "Needed - every participant times the options per participant\n" +
            "To spare - seats nobody needs\n" +
            "Missing - the dashed red bar; that many seats are short, so some participants cannot be fully allocated\n" +
            "Wished first beyond capacity - options more participants want first than they have seats; the lottery decides there";

        public static string OptionsPerParticipant { get; } =
            "How many different options every participant ends up with\n" +
            "Short of seats - some participants get fewer and count as not fully allocated\n" +
            "Few wishes - a participant with fewer wishes than this gets the rest only from free seats";

        public static string Lottery { get; } =
            "Decides in which order the participants get their wishes\n" +
            "Lottery number - everyone draws one number; in that order each takes their highest wish that still has a seat, the order reversed every round when everyone needs several\n" +
            "Rank by rank (v2.0) - all first wishes are handled first, then all second wishes, and so on; where an option has more of them than seats, a draw decides";

        public static string FreeSeats { get; } =
            "For participants still short of options after their wishes\n" +
            "On - they draw for the seats left over, every free seat equally likely, one per round in the order of the lottery\n" +
            "Off - they stay short and count as not fully allocated\n" +
            "In the result - a free seat shows in violet with its own icon";

        public static string WishesThatCount { get; } =
            "Only the first wishes of every participant take part\n" +
            "Later wishes - left out, as if they were not there\n" +
            "All - every wish counts, also wishes added later";

        public static string FixedSeed { get; } =
            "The seed is the starting point of the random draw\n" +
            "Same data and seed - the same lottery numbers and the same result, so anyone can check a result\n" +
            "Off - every run draws anew; the seed it used shows under the result and can be copied";


        // === result step ===

        public static string ChoicesGranted { get; } =
            "The places of the result by the wish they were granted for\n" +
            "Blue - a wish, the first the strongest and every later one paler\n" +
            "Violet - a free seat from the lottery\n" +
            "Yellow - an option set by hand\n" +
            "Not allocated - places that stayed empty because a participant got fewer than needed";

        public static string Details { get; } =
            "Why every ticked participant got what they got, or who got every ticked option\n" +
            "Green - a wish that was granted\n" +
            "Red - a wish that was missed, with the reason on hover\n" +
            "No fill - a wish that was not needed, because enough were granted before it\n" +
            "Violet - a free seat from the lottery\n" +
            "Yellow - an option set by hand";


        // === import ===

        public static string AttributeColumns { get; } =
            "The columns between the name and the first priority that describe a participant, such as a department\n" +
            "Guess - taken from the headers when a file is chosen; correct it where the headers say nothing\n" +
            "0 - the priorities start right after the name";
    }
}
