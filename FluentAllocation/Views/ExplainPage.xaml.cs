using System;
using System.Numerics;
using FluentAllocation.Controls;
using FluentAllocation.Engines;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace FluentAllocation.Views
{
    // the "How the Allocation Works" page:
    // - the bar, whose two toggles switch what the example runs with
    // - the example in the tables of the app, section by section
    // - the pairs that go one under the other in a narrow window
    // - the round corners of the flat tables
    public sealed partial class ExplainPage : Page
    {
        // --- pairs, by the width of the sections ---
        private const double PairStackWidth = 720; // tuned; below it the participants table and the options table go one under the other
        private const double DrawStackWidth = 880; // first cut; below it the lottery order goes under the lottery list: ten draw cells of 84 are 840, plus the arrow and its two gaps
        private const double StackGap = 16; // between the two parts of a pair that stand one under the other; as the gap between them side by side

        // --- flat tables ---
        private const double FlatTableRadius = 3; // derived; the corner of the frame, 4, less its stroke of 1

        public ExplainPage()
        {
            InitializeComponent();

            ParticipantsTable.CountText = _ => "5 participants, one option each";
            ParticipantsTable.Model = ExplainExample.Participants();
            OptionsTable.CountText = _ => "6 seats";
            OptionsTable.Model = ExplainExample.Options();
            DifferenceTable.Model = ExplainExample.Difference();
            ShowExample(freeSeats: true, byHand: false);
        }

        // the two tile titles, each the reason box the Result step shows that outcome in
        public ReasonLine FreeSeatTitle { get; } = new("Free seat", "drawn by the lottery", string.Empty, "Free seat", ReasonKind.FreeSeat);

        public ReasonLine ByHandTitle { get; } = new("Set by hand", "an option changed in the result", string.Empty, "Set by hand", ReasonKind.ByHand);


        // === bar ===

        // one of the two toggles was clicked
        private void Toggle_Click(object sender, RoutedEventArgs e) => ShowExample(FreeSeatsToggle.IsChecked == true, ByHandToggle.IsChecked == true);

        // sets every table, choice bar, legend entry and text that depends on the two toggles
        //
        // freeSeats: whoever finds every wish full draws a free seat, or gets nothing
        // byHand: Parker is moved by hand after the run, as a last step
        private void ShowExample(bool freeSeats, bool byHand)
        {
            TurnsLead.Text = "Then one turn each, in that order: the highest wish that still has a seat. "
                + (freeSeats ? "Whoever finds every wish full draws a free seat." : "Whoever finds every wish full gets nothing.");
            TurnsTable.Model = ExplainExample.Turns(freeSeats, byHand);
            FreeSeatKey.Visibility = freeSeats ? Visibility.Visible : Visibility.Collapsed;
            ByHandKey.Visibility = byHand ? Visibility.Visible : Visibility.Collapsed;
            OutcomeKeys.Visibility = freeSeats || byHand ? Visibility.Visible : Visibility.Collapsed;
            TurnsNote.Text = "The squares are the seats of a week after the turn."
                + (freeSeats ? string.Empty : " Avery finds both wishes full, and both seats in Week 31 stay free.")
                + (byHand ? " Last, after the run, Parker is moved by hand to Week 31, which still has a seat; the seat in Week 30 is free again." : string.Empty);

            RoundsTable.Model = ExplainExample.Rounds(freeSeats, byHand);
            RoundsByHand.Visibility = byHand ? Visibility.Visible : Visibility.Collapsed;
            RoundsLast.Text = freeSeats
                ? " - Avery and Robin each draw one of the seats left over"
                : " - off, so Avery and Robin get nothing, and one seat in Week 30 and both in Week 31 stay free";

            LotteryResultTable.CountText = _ => ExplainExample.LotteryCount(freeSeats);
            LotteryResultTable.Model = ExplainExample.LotteryResult(freeSeats, byHand);
            LotteryBar.Parts = ExplainExample.LotteryChoices(freeSeats, byHand);
            RankResultTable.CountText = _ => ExplainExample.RankCount(freeSeats);
            RankResultTable.Model = ExplainExample.RankResult(freeSeats, byHand);
            RankBar.Parts = ExplainExample.RankChoices(freeSeats, byHand);
        }


        // === lottery number section ===

        // a draw cell was loaded: shows the name in it and marks it like the current cell of a table
        private void DrawnCell_Loaded(object sender, RoutedEventArgs e)
        {
            var cell = (DataTableCell)sender;
            cell.Show(new TableCell((string)cell.Tag), null);
            cell.SetMarked(true);
        }


        // === pairs, of every section ===

        // the stack of the sections changed its size: puts each pair side by side or one under the other
        private void Root_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            Stack(ExamplePair, 1, e.NewSize.Width < PairStackWidth, StackGap);

            // the draw-arrow-icon goes away once the lottery order stands under the lottery list
            bool stacked = e.NewSize.Width < DrawStackWidth;
            Stack(DrawPair, 2, stacked, StackGap);
            DrawArrow.Visibility = stacked ? Visibility.Collapsed : Visibility.Visible;
        }

        // puts the last part of a pair under the first, or back beside it in its column
        private static void Stack(Grid pair, int column, bool stacked, double gap)
        {
            var second = (FrameworkElement)pair.Children[^1];
            pair.RowSpacing = stacked ? gap : 0; // an empty second row still takes its spacing
            Grid.SetColumn(second, stacked ? 0 : column);
            Grid.SetRow(second, stacked ? 1 : 0);
            Grid.SetColumnSpan((FrameworkElement)pair.Children[0], stacked ? pair.ColumnDefinitions.Count : 1);
            Grid.SetColumnSpan(second, stacked ? pair.ColumnDefinitions.Count : 1);
        }


        // === flat tables, of every section ===

        // the frame of a flat table changed its size: clips the table to the round corners of the frame
        //
        // a Border does not cut the fills of its child to its CornerRadius, so the rows would stand over the corners
        private void FlatTable_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var frame = (Border)sender;
            Visual table = ElementCompositionPreview.GetElementVisual(frame.Child);
            CompositionRoundedRectangleGeometry shape = table.Compositor.CreateRoundedRectangleGeometry();
            shape.Size = new Vector2((float)Math.Max(0, e.NewSize.Width - 2), (float)Math.Max(0, e.NewSize.Height - 2)); // less the stroke of 1 on each side
            shape.CornerRadius = new Vector2((float)FlatTableRadius);
            table.Clip = table.Compositor.CreateGeometricClip(shape);
        }
    }
}
