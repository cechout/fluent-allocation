namespace FluentAllocation.Models
{
    // one of the things participants compete for: a row of sheet 2 of a source workbook, or of the options table
    public sealed class Option
    {
        public Option(int id, SheetValue name, int capacity)
        {
            Id = id;
            Name = name;
            Capacity = capacity;
        }

        public int Id { get; }
        public SheetValue Name { get; }
        public int Capacity { get; } // seats as the source gives them; the engine counts down a copy
    }
}
