using System.Collections.Generic;

namespace FluentAllocation.Models
{
    // the data of a run, in source order; read from a source workbook, or from the tables of a project
    public sealed class AllocationInput
    {
        public AllocationInput(IReadOnlyList<Participant> participants, IReadOnlyList<Option> options, IReadOnlyList<string> attributeNames)
        {
            Participants = participants;
            Options = options;
            AttributeNames = attributeNames;
        }

        public IReadOnlyList<Participant> Participants { get; }
        public IReadOnlyList<Option> Options { get; }
        public IReadOnlyList<string> AttributeNames { get; } // in column order
    }
}
