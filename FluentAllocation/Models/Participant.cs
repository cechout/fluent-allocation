using System.Collections.Generic;

namespace FluentAllocation.Models
{
    // one participant: a row of sheet 1 of a source workbook, or of the participants table
    public sealed class Participant
    {
        public Participant(int id, SheetValue name, IReadOnlyDictionary<string, SheetValue> attributes, IReadOnlyList<int> priorities)
        {
            Id = id;
            Name = name;
            Attributes = attributes;
            Priorities = priorities;
        }

        public int Id { get; }
        public SheetValue Name { get; }
        public IReadOnlyDictionary<string, SheetValue> Attributes { get; } // keyed by the attribute name from row 1, case-insensitive
        public IReadOnlyList<int> Priorities { get; } // option ids, priority 1 first, with the skipped cells already taken out
    }
}
