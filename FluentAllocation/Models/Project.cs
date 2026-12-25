namespace FluentAllocation.Models
{
    // one allocation as a project file holds it: the data, how to allocate it, and the last result
    public sealed record Project
    {
        public required AllocationInput Input { get; init; }
        public AllocationRules Rules { get; init; } = new AllocationRules();

        // the attribute the exported result is grouped by; null writes no group sheet
        public string? GroupAttribute { get; init; }

        // null until the first run
        public AllocationResult? Result { get; init; }

        public static Project Empty { get; } = new Project
        {
            Input = new AllocationInput([], [], [])
        };

        // a fresh import counts every priority it read and gives each participant one option
        public static Project FromImport(AllocationInput input, SourceLayout layout)
        {
            return new Project
            {
                Input = input,
                Rules = new AllocationRules { PriorityCount = layout.PriorityCount, OptionsPerParticipant = 1 }
            };
        }
    }
}
