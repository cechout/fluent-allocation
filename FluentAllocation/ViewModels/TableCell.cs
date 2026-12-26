using CommunityToolkit.Mvvm.ComponentModel;

namespace FluentAllocation.ViewModels
{
    public enum CellSeverity
    {
        None,
        Warning,
        Error
    }

    // one editable cell of a table: its text and, after a check, what is wrong with it
    public partial class TableCell : ObservableObject
    {
        public TableCell(string text) => Text = text;

        [ObservableProperty]
        public partial string Text { get; set; }

        [ObservableProperty]
        public partial CellSeverity Severity { get; set; }

        // null while the cell is fine, so no empty tooltip shows
        [ObservableProperty]
        public partial string? Problem { get; set; }

        public void Mark(CellSeverity severity, string? problem)
        {
            Severity = severity;
            Problem = problem;
        }
    }
}
