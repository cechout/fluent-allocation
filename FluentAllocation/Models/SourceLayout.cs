namespace FluentAllocation.Models
{
    // how much of a source workbook is read: the rows of both sheets and the columns of sheet 1;
    // SourceWorkbookReader.Detect finds all but the attribute columns, which the import asks for
    public sealed record SourceLayout
    {
        public int ParticipantCount { get; init; }
        public int OptionCount { get; init; }
        public int AttributeCount { get; init; }
        public int PriorityCount { get; init; }
    }
}
