namespace FluentAllocation.Views
{
    // the texts of the info popups:
    // a lead line, then one line "Term - explanation" each, with no period at a line end
    public static class InfoTexts
    {
        // === Lottery step ===

        // settings card "Lottery"
        public static string Lottery { get; } =
            "Decides in which order the participants get their wishes\n" +
            "Lottery number - everyone draws one number; in that order each takes their highest wish that still has a seat, the order reversed every round when everyone needs several\n" +
            "Rank by rank (v2.0) - all first wishes are handled first, then all second wishes, and so on; where an option has more of them than seats, a draw decides";

        // settings card "Free Seats"
        public static string FreeSeats { get; } =
            "For participants still short of options after their wishes\n" +
            "On - they draw for the seats left over, every free seat equally likely, one per round in the order of the lottery\n" +
            "Off - they stay short and count as not fully allocated\n" +
            "In the result a free seat shows in violet with its own icon";

        // settings card "Fixed Seed"
        public static string FixedSeed { get; } =
            "The seed is the starting point of the random draw; the same data and seed give the same result\n" +
            "On - every run draws with this seed, so a result can be checked or drawn again\n" +
            "Off - every run draws with a new seed, which shows under the result and can be copied";


        // === Result step ===

        // choice bar
        public static string ChoicesGranted { get; } =
            "The places of the result by the wish they were granted for\n" +
            "Blue - a wish, the first the strongest and every later one paler\n" +
            "Violet - a free seat from the lottery\n" +
            "Yellow - an option set by hand\n" +
            "Not allocated - places that stayed empty because a participant got fewer than needed";

        // details pane
        public static string Details { get; } =
            "Why every ticked participant got what they got, or who got every ticked option\n" +
            "Green - a wish that was granted\n" +
            "Red - a wish that was missed, with the reason on hover\n" +
            "No fill - a wish that was not needed, because enough were granted before it\n" +
            "Violet - a free seat from the lottery\n" +
            "Yellow - an option set by hand";


        // === import dialog ===

        // attribute columns box
        public static string AttributeColumns { get; } =
            "The columns between the name and the first priority that describe a participant, such as a department\n" +
            "Guess - taken from the headers when a file is chosen; correct it where the headers say nothing\n" +
            "0 - the priorities start right after the name";
    }
}
