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
    // how the allocation works: one example in the tables of the app, then the points; a tab of its own, opened once
    public sealed partial class ExplainPage : Page
    {
        // below this width of the page the two tables of the example go one under the other (Daniel: a window 765 wide)
        private const double PairStackWidth = 720;

        // below this width the two rows of the draw no longer fit side by side: ten cells of 84, the arrow and its gaps
        private const double DrawStackWidth = 880;

        private const double StackGap = 16; // between the two parts of a pair once they stand one under the other
        private const double FlatTableRadius = 3; // inside the frame of a flat table, whose own corner is 4

        public ExplainPage()
        {
            InitializeComponent();

            ParticipantsTable.CountText = _ => "5 participants, one option each";
            ParticipantsTable.Model = ExplainExample.Participants();
            OptionsTable.CountText = _ => "5 seats";
            DifferenceTable.Model = ExplainExample.Difference();
            ShowExample(freeSeats: true, byHand: false);
        }

        // the titles of the two tiles about an outcome that is no wish, in the box the result shows it in
        public ReasonLine FreeSeatTitle { get; } = new("Free seat", "drawn by the lottery", string.Empty, "Free seat", ReasonKind.FreeSeat);

        public ReasonLine ByHandTitle { get; } = new("Set by hand", "an option changed in the result", string.Empty, "Set by hand", ReasonKind.ByHand);


        // === the example ===

        private void Toggle_Click(object sender, RoutedEventArgs e) => ShowExample(FreeSeatsToggle.IsChecked == true, ByHandToggle.IsChecked == true);

        // everything that comes out differently with the free seats and without them, and with Parker set by hand
        private void ShowExample(bool freeSeats, bool byHand)
        {
            OptionsTable.Model = ExplainExample.Options(byHand);
            ByHandNote.Visibility = byHand ? Visibility.Visible : Visibility.Collapsed;

            TurnsLead.Text = "Then one turn each, in that order: the highest wish that still has a seat. "
                + (freeSeats ? "Whoever finds every wish full draws a free seat." : "Whoever finds every wish full gets nothing.");
            TurnsTable.Model = ExplainExample.Turns(freeSeats, byHand);
            TurnsNote.Text = "A wish is green when it was granted and red when its option was full. The squares are the seats of a week after the turn: gray taken, framed taken in this turn"
                + (freeSeats ? ", violet a free seat" : string.Empty)
                + (byHand ? ", yellow set by hand. Parker keeps the seat from the earlier run and takes no turn." : ".")
                + (freeSeats ? string.Empty : byHand ? " Avery finds both wishes full, and a seat in Week 30 stays free." : " Avery finds both wishes full, and the seat in Week 31 stays free.");

            RoundsTable.Model = ExplainExample.Rounds(freeSeats, byHand);
            RoundsByHand.Visibility = byHand ? Visibility.Visible : Visibility.Collapsed;
            RoundsLast.Text = freeSeats
                ? (byHand ? " - Avery and Robin each draw one of the two seats left over in Week 30" : " - Avery and Robin each draw one of the seats left over")
                : (byHand ? " - off, so Avery and Robin get nothing, and both seats of Week 30 stay free" : " - off, so Avery and Robin get nothing, and Week 30 and Week 31 keep a seat each");

            LotteryResultTable.CountText = _ => ExplainExample.LotteryCount(freeSeats);
            LotteryResultTable.Model = ExplainExample.LotteryResult(freeSeats, byHand);
            LotteryBar.Parts = ExplainExample.LotteryChoices(freeSeats, byHand);
            RankResultTable.CountText = _ => ExplainExample.RankCount(freeSeats);
            RankResultTable.Model = ExplainExample.RankResult(freeSeats, byHand);
            RankBar.Parts = ExplainExample.RankChoices(freeSeats, byHand);
        }

        // a participant of the draw is a table cell on its own, marked like the current cell of a table
        private void DrawnCell_Loaded(object sender, RoutedEventArgs e)
        {
            var cell = (DataTableCell)sender;
            cell.Show(new TableCell((string)cell.Tag), null);
            cell.SetMarked(true);
        }


        // === narrow window ===

        private void Root_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            Stack(ExamplePair, 1, e.NewSize.Width < PairStackWidth, StackGap);

            // the draw: the order goes under the list once it would be cut off, and the arrow between them goes away
            bool stacked = e.NewSize.Width < DrawStackWidth;
            Stack(DrawPair, 2, stacked, StackGap);
            DrawArrow.Visibility = stacked ? Visibility.Collapsed : Visibility.Visible;
        }

        // cuts a flat table to the round corners of its frame
        private void FlatTable_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var frame = (Border)sender;
            Visual table = ElementCompositionPreview.GetElementVisual(frame.Child);
            CompositionRoundedRectangleGeometry shape = table.Compositor.CreateRoundedRectangleGeometry();
            shape.Size = new Vector2((float)Math.Max(0, e.NewSize.Width - 2), (float)Math.Max(0, e.NewSize.Height - 2));
            shape.CornerRadius = new Vector2((float)FlatTableRadius);
            table.Clip = table.Compositor.CreateGeometricClip(shape);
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
    }
}
