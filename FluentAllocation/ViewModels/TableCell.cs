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
    //
    // the frames are opacities, so a cell template can stack a red and an amber frame and bind both without a
    // converter, and the view model holds no brush
    public partial class TableCell : ObservableObject
    {
        public TableCell(string text) => Text = text;

        [ObservableProperty]
        public partial string Text { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ErrorOpacity), nameof(WarningOpacity))]
        public partial CellSeverity Severity { get; set; }

        // null while the cell is fine, so no empty tooltip shows
        [ObservableProperty]
        public partial string? Problem { get; set; }

        public double ErrorOpacity => Severity == CellSeverity.Error ? 1 : 0;
        public double WarningOpacity => Severity == CellSeverity.Warning ? 1 : 0;

        public void Mark(CellSeverity severity, string? problem)
        {
            Severity = severity;
            Problem = problem;
        }
    }
}
