using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Views
{
    // how the allocation works: one example in the tables of the app, then the points; a tab of its own, opened once
    public sealed partial class ExplainPage : Page
    {
        // below this width of the page what stands side by side goes one under the other (first cut)
        private const double PairStackWidth = 760;

        private const double StackGap = 16; // between the two parts of a pair once they stand one under the other

        public ExplainPage()
        {
            InitializeComponent();

            ParticipantsTable.CountText = _ => "5 participants, one option each";
            ParticipantsTable.Model = ExplainExample.Participants();
            OptionsTable.CountText = _ => "5 seats";
            OptionsTable.Model = ExplainExample.Options();
            TurnsTable.CountText = _ => "Sorted by lottery number";
            TurnsTable.Model = ExplainExample.Turns();
            RoundsTable.CountText = _ => "One column per round";
            RoundsTable.Model = ExplainExample.Rounds();
            LotteryResultTable.CountText = _ => "5 of 5 allocated";
            LotteryResultTable.Model = ExplainExample.LotteryResult();
            RankResultTable.CountText = _ => "5 of 5 allocated";
            RankResultTable.Model = ExplainExample.RankResult();
        }


        // === narrow window ===

        private void Root_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool stacked = e.NewSize.Width < PairStackWidth;
            foreach (Grid pair in new[] { ExamplePair, RoundsPair, ResultPair, SeatsPair, FairPair })
            {
                Stack(pair, 1, stacked, StackGap);
            }
            Stack(DifferencePair, 1, stacked, 0); // two points, which keep the gap of points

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
