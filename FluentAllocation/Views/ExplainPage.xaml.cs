using FluentAllocation.Controls;
using FluentAllocation.Engines;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Views
{
    // how the allocation works: one example in the tables of the app, then the points; a tab of its own, opened once
    public sealed partial class ExplainPage : Page
    {
        // below this width of the page what stands side by side goes one under the other; 0 for never, until
        // the width it takes is known
        private const double PairStackWidth = 0;

        private const double StackGap = 16; // between the two parts of a pair once they stand one under the other
        private const double TileGap = 8; // between two tiles, beside and under each other

        public ExplainPage()
        {
            InitializeComponent();

            ParticipantsTable.CountText = _ => "5 participants, one option each";
            ParticipantsTable.Model = ExplainExample.Participants();
            OptionsTable.CountText = _ => "5 seats";
            OptionsTable.Model = ExplainExample.Options();
            DifferenceTable.Model = ExplainExample.Difference();
            ShowExample(freeSeats: true);
        }

        // the titles of the two tiles about an outcome that is no wish, in the box the result shows it in
        public ReasonLine FreeSeatTitle { get; } = new("Free seat", "drawn by the lottery", string.Empty, "Free seat", ReasonKind.FreeSeat);

        public ReasonLine ByHandTitle { get; } = new("Set by hand", "an option changed in the result", string.Empty, "Set by hand", ReasonKind.ByHand);


        // === the example ===

        private void FreeSeatsToggle_Click(object sender, RoutedEventArgs e) => ShowExample(FreeSeatsToggle.IsChecked == true);

        // everything that comes out differently with the free seats and without them
        private void ShowExample(bool freeSeats)
        {
            TurnsLead.Text = "Then one turn each, in that order: the highest wish that still has a seat. "
                + (freeSeats ? "Whoever finds every wish full draws a free seat." : "Whoever finds every wish full gets nothing.");
            TurnsTable.Model = ExplainExample.Turns(freeSeats);
            TurnsNote.Text = "A wish is green when it was granted and red when its option was full. The squares are the seats of a week after the turn: gray taken, framed taken in this turn"
                + (freeSeats ? ", violet a free seat." : ". Avery finds both wishes full, and the seat in Week 31 stays free.");

            RoundsTable.Model = ExplainExample.Rounds(freeSeats);
            RoundsLast.Text = freeSeats
                ? " - Avery and Robin each draw one of the seats left over"
                : " - off, so Avery and Robin get nothing, and Week 30 and Week 31 keep a seat each";

            LotteryResultTable.CountText = _ => ExplainExample.LotteryCount(freeSeats);
            LotteryResultTable.Model = ExplainExample.LotteryResult(freeSeats);
            LotteryBar.Parts = ExplainExample.LotteryChoices(freeSeats);
            RankResultTable.CountText = _ => ExplainExample.RankCount(freeSeats);
            RankResultTable.Model = ExplainExample.RankResult(freeSeats);
            RankBar.Parts = ExplainExample.RankChoices(freeSeats);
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
            bool stacked = e.NewSize.Width < PairStackWidth;
            Stack(ExamplePair, 1, stacked, StackGap);
            Stack(ResultPair, 1, stacked, StackGap);
            Stack(SeatsPair, 1, stacked, TileGap);
            Stack(FairPair, 1, stacked, StackGap);

            // the draw: the order goes under the list, and the arrow between them goes away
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
    }
}
