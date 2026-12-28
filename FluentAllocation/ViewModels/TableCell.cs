using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.Models;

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
        public TableCell(string text, SheetValue? source = null)
        {
            Text = text;
            Source = source;
        }

        // the imported value the text came from, so a number or a date stays one while its text is not changed
        public SheetValue? Source { get; }

        public SheetValue Value => Source != null && Source.Text == Text ? Source : Text.Length == 0 ? SheetValue.Empty : new SheetValue(Text, Text);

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

    // a cell drawn as a small bar of parts against a whole (the seats of an option by the choice they went to); its
    // text ("2 / 2") is what it sorts, filters and copies by
    public sealed class BarCell : TableCell
    {
        public BarCell(string text, IReadOnlyList<ChoicePart> parts) : base(text)
        {
            Parts = parts;
        }

        public IReadOnlyList<ChoicePart> Parts { get; }
    }
}
