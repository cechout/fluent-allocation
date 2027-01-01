using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.Models;

namespace FluentAllocation.ViewModels
{
    // what a check or a result says about a cell, which picks the fill of its cell box
    public enum CellSeverity
    {
        None,
        Warning,
        Error,
        Marked, // set apart in a fill of its own (an option set by hand), walked as no problem
        Drawn, // set apart in the fill of a free seat, walked as no problem
        Granted // in the fill of a wish that was granted, walked as no problem
    }

    // one cell of a data table: its text and, after a check, what is wrong with it
    public partial class TableCell : ObservableObject
    {
        public TableCell(string text, SheetValue? source = null)
        {
            Text = text;
            Source = source;
        }

        // the imported value the text came from, so a number or a date stays one while its text is not changed
        public SheetValue? Source { get; }

        // the value a run reads: the imported one while its text is not changed, else the text as typed
        public SheetValue Value => Source != null && Source.Text == Text ? Source : Text.Length == 0 ? SheetValue.Empty : new SheetValue(Text, Text);

        [ObservableProperty]
        public partial string Text { get; set; }

        [ObservableProperty]
        public partial CellSeverity Severity { get; set; }

        // null while the cell is fine, so no empty tooltip shows
        [ObservableProperty]
        public partial string? Problem { get; set; }

        // the lead glyph (the pencil of an option set by hand); null for none
        [ObservableProperty]
        public partial string? Glyph { get; set; }

        // sets what a check or a result says about the cell, and what is wrong with it, together
        public void Mark(CellSeverity severity, string? problem)
        {
            Severity = severity;
            Problem = problem;
        }
    }

    // a seat of an option in a seats cell
    public enum SeatState
    {
        Free,
        Taken, // taken in a turn before
        TakenNow, // taken in this turn, for a wish
        FreeSeat, // drawn as a free seat in a turn before
        FreeSeatNow, // taken in this turn, drawn as a free seat
        ByHand, // set by hand in a step before
        ByHandNow // set by hand in the step shown
    }

    // a seats cell:
    // drawn as the seats of an option, a seat square each;
    // its text, the seats taken of the seats there are, is not shown:
    // 2 of 3 seats taken → "2 / 3"
    public sealed class SeatsCell : TableCell
    {
        public SeatsCell(IReadOnlyList<SeatState> seats) : base($"{seats.Count(seat => seat != SeatState.Free)} / {seats.Count}")
        {
            Seats = seats;
        }

        public IReadOnlyList<SeatState> Seats { get; }
    }

    // a bar cell:
    // drawn as a small bar of parts against a whole (the seats of an option by the choice they went to);
    // its text ("2 / 2") is what it sorts, filters and copies by
    public sealed partial class BarCell : TableCell
    {
        public BarCell(string text, IReadOnlyList<ChoicePart> parts, double share = 1, string? widestText = null) : base(text)
        {
            Parts = parts;
            Share = share;
            WidestText = widestText ?? text;
        }

        [ObservableProperty]
        public partial IReadOnlyList<ChoicePart> Parts { get; set; }

        // the length of the bar against the longest of its column (its capacity against the largest), 0 to 1
        [ObservableProperty]
        public partial double Share { get; set; }

        // the widest text of the column, so every bar starts and ends in the same place whatever its text
        [ObservableProperty]
        public partial string WidestText { get; set; }

        // what goes past the whole (the wishes past the capacity), drawn as a second bar after a gap; empty for none
        [ObservableProperty]
        public partial IReadOnlyList<ChoicePart> Overflow { get; set; } = [];
    }
}
