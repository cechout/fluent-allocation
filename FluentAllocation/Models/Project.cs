namespace FluentAllocation.Models
{
    // one allocation as a project file holds it: the data, how to allocate it, and the last result
    public sealed record Project
    {
        public required ProjectData Data { get; init; }
        public AllocationRules Rules { get; init; } = new AllocationRules();

        // the attribute the exported result is grouped by; null writes no group sheet
        public string? GroupAttribute { get; init; }

        // the seed every run draws with, to repeat a lottery; null draws a fresh one each time
        public int? FixedSeed { get; init; }

        // null until the first run
        public ProjectResult? Result { get; init; }

        // a new project starts with empty tables and three priorities to fill; first cut
        public static Project Empty { get; } = new Project
        {
            Data = ProjectData.Empty,
            Rules = new AllocationRules { PriorityCount = 3, OptionsPerParticipant = 1 }
        };

        // a fresh import counts every priority it read and gives each participant one option
        public static Project FromImport(AllocationInput input, SourceLayout layout)
        {
            return new Project
            {
                Data = ProjectData.FromInput(input),
                Rules = new AllocationRules { PriorityCount = layout.PriorityCount, OptionsPerParticipant = 1 }
            };
        }

        // the data changed; a result stays, marked as older than the data
        public Project WithData(ProjectData data) => this with { Data = data, Result = Result == null ? null : Result with { DataChanged = true } };
    }
}
