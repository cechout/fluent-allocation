using System.Collections.Generic;
using FluentAllocation.Controls;
using FluentAllocation.Engines;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Views
{
    // how the allocation works: one example in pictures, then the points; a tab of its own, opened once
    public sealed partial class ExplainPage : Page
    {
        // below this width of the page the cards that stand side by side go one under the other (first cut)
        private const double PairStackWidth = 960;

        private const double RoundLabelWidth = 88;
        private const double RoundCellGap = 4; // between two boxes of one cell

        public ExplainPage()
        {
            InitializeComponent();
            BuildRounds();
        }

        // (a Visibility, not a bool: the cast x:Bind writes for a static function in a template does not compile)
        public static Visibility ShownWith(string text) => text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;


        // === the rounds of rank by rank ===

        // a column per option under its name and seats, a row per round; every cell lists who wanted the option
        // in that round, in the fill of what came of it
        private void BuildRounds()
        {
            IReadOnlyList<ExampleOption> options = ExplainExample.Options;
            RoundsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(RoundLabelWidth) });
            foreach (ExampleOption _ in options) RoundsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            RoundsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int column = 0; column < options.Count; column++)
            {
                var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 8) };
                head.Children.Add(new TextBlock { Text = options[column].Name, VerticalAlignment = VerticalAlignment.Center });
                head.Children.Add(new SeatSquares { Seats = options[column].Seats, VerticalAlignment = VerticalAlignment.Center });
                Place(head, 0, column + 1);
            }

            for (int index = 0; index < ExplainExample.Rounds.Count; index++)
            {
                ExampleRound round = ExplainExample.Rounds[index];
                int row = index + 1;
                RoundsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                // the line on top of the row runs through the gaps of the columns too
                var line = new Border { Style = (Style)Resources["RowLineStyle"], MinHeight = 0, Margin = new Thickness(0, 0, 0, 0) };
                Grid.SetColumnSpan(line, options.Count + 1);
                Place(line, row, 0);

                var label = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
                label.Children.Add(new TextBlock { Text = round.Name });
                label.Children.Add(new TextBlock { Text = round.Detail, Style = (Style)Resources["NoteStyle"] });
                Place(label, row, 0);

                for (int column = 0; column < round.Cells.Count; column++)
                {
                    // (a reason box reaches out by 8 on each side, which the cell gives back)
                    // (as wide as their names, like the boxes of a wish everywhere else)
                    var cell = new StackPanel { Spacing = RoundCellGap, Margin = new Thickness(8, 8, 8, 8) };
                    foreach (ReasonLine candidate in round.Cells[column].Candidates) cell.Children.Add(new ReasonBox { Line = candidate, HorizontalAlignment = HorizontalAlignment.Left });
                    if (round.Cells[column].Note.Length > 0)
                    {
                        cell.Children.Add(new TextBlock { Text = round.Cells[column].Note, Style = (Style)Resources["NoteStyle"], Margin = new Thickness(-8, 0, -8, 0) });
                    }
                    Place(cell, row, column + 1);
                }
            }
        }

        private void Place(FrameworkElement element, int row, int column)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            RoundsGrid.Children.Add(element);
        }


        // === narrow window ===

        private void Root_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool stacked = e.NewSize.Width < PairStackWidth;
            foreach (Grid pair in new[] { LotteryPair, ResultPair, SeatsPair, FairPair })
            {
                pair.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
                var second = (FrameworkElement)pair.Children[1];
                Grid.SetColumn(second, stacked ? 0 : 1);
                Grid.SetRow(second, stacked ? 1 : 0);
            }
        }
    }
}
