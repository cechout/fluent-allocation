using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;

namespace FluentAllocation.Controls
{
    // the choice bar:
    // the places of a result split by the wish they were granted for, drawn like a graph card
    // - status row: names the whole and carries its sum gray at the right, where a graph card has its y-max
    // - track: the card; a part is the area fill of a graph closed off by its line, the places nobody got the empty rest
    // - overflow track: what goes past the whole, a second bar after a gap
    // - hover label: the name and value of the part under the pointer
    // - legend: every part with its color and value under the bar, wrapping in a narrow view
    public sealed partial class ChoiceBar : UserControl
    {
        // === constants ===

        // --- measures ---
        // in px; the markup reads them through the function bindings
        private const double BarHeight = 40; // track height; a graph card
        private const double TitleInset = 7.4; // left of the title and the legend; the title of a graph card
        private const double ValueInset = 7.4; // right of the total and the legend
        private const double TextGap = 4; // the text box above and below the bar, as from a graph card title to its graph
        private const double SwatchSize = 10; // the color of a part in the legend, as tall as its caption text (first cut)
        private const double OverflowGap = 4; // between the track and the overflow track, as in a bar cell


        // === fields ===

        private readonly BarHoverLabel _hoverLabel;

        // the drawn parts of the track and the overflow track, each with its x from and to inside the frame of the track;
        // the hover label finds the part under the pointer in it
        private List<(double Start, double End, ChoicePart Part, Windows.UI.Color Color)> _drawn = [];
        private Point? _hoverPosition; // the pointer over the track, null while it is elsewhere


        // === constructor ===

        public ChoiceBar()
        {
            InitializeComponent();
            _hoverLabel = new BarHoverLabel(HoverCanvas);
            ActualThemeChanged += (_, _) => Rebuild(); // the brushes of the parts and the legend come from code, per theme
        }


        // === dependency properties ===

        // DependencyProperty: Parts
        // the parts of the whole, in the order they lie in the track
        public IReadOnlyList<ChoicePart> Parts
        {
            get => (IReadOnlyList<ChoicePart>)GetValue(PartsProperty);
            set => SetValue(PartsProperty, value);
        }
        public static readonly DependencyProperty PartsProperty =
            DependencyProperty.Register(nameof(Parts), typeof(IReadOnlyList<ChoicePart>), typeof(ChoiceBar),
                new PropertyMetadata(null, (d, _) => ((ChoiceBar)d).SizeBars()));

        // DependencyProperty: Overflow
        // what goes past the whole, drawn as a second bar after a gap; empty for none
        public IReadOnlyList<ChoicePart> Overflow
        {
            get => (IReadOnlyList<ChoicePart>)GetValue(OverflowProperty);
            set => SetValue(OverflowProperty, value);
        }
        public static readonly DependencyProperty OverflowProperty =
            DependencyProperty.Register(nameof(Overflow), typeof(IReadOnlyList<ChoicePart>), typeof(ChoiceBar),
                new PropertyMetadata(null, (d, _) => ((ChoiceBar)d).SizeBars()));

        // DependencyProperty: Title
        // the name of the whole, at the left of the status row
        public string Title
        {
            get => (string)GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }
        public static readonly DependencyProperty TitleProperty =
            DependencyProperty.Register(nameof(Title), typeof(string), typeof(ChoiceBar), new PropertyMetadata(string.Empty));

        // DependencyProperty: Info
        // what the bar shows, in the info popup behind its title; no info-button while empty
        public string Info
        {
            get => (string)GetValue(InfoProperty);
            set => SetValue(InfoProperty, value);
        }
        public static readonly DependencyProperty InfoProperty =
            DependencyProperty.Register(nameof(Info), typeof(string), typeof(ChoiceBar), new PropertyMetadata(string.Empty));

        // DependencyProperty: TotalText
        // the total, at the right of the status row
        public string TotalText
        {
            get => (string)GetValue(TotalTextProperty);
            set => SetValue(TotalTextProperty, value);
        }
        public static readonly DependencyProperty TotalTextProperty =
            DependencyProperty.Register(nameof(TotalText), typeof(string), typeof(ChoiceBar), new PropertyMetadata(string.Empty));


        // === function bindings ===

        // the measures of the markup, from the constants
        private double GetBarHeight() => BarHeight;
        private CornerRadius GetTrackCornerRadius() => new(ChoiceBarParts.TrackCornerRadius);
        private Thickness GetStatusRowMargin() => new(0, 0, 0, TextGap - 1);
        private Thickness GetTitleInset() => new(TitleInset, 0, 0, 0);
        private bool HasInfo(string info) => !string.IsNullOrEmpty(info);
        private Thickness GetValueInset() => new(0, 0, ValueInset, 0);
        private Thickness GetLegendMargin() => new(TitleInset, TextGap, ValueInset, 0);


        // === events ===

        // track: a new size draws its parts again
        private void Track_SizeChanged(object sender, SizeChangedEventArgs e) => Rebuild();

        // row of the track and the overflow track: a new width is shared out between the two again
        private void BarArea_SizeChanged(object sender, SizeChangedEventArgs e) => SizeBars();

        // --- hover label ---

        // the pointer moved over the row of the track and the overflow track: the hover label follows it
        private void Track_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            _hoverPosition = e.GetCurrentPoint(HoverCanvas).Position;
            UpdateHover();
        }

        // the pointer left the row of the track and the overflow track: the hover label hides
        private void Track_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _hoverPosition = null;
            UpdateHover();
        }


        // === hover label ===

        // shows the name and value of the part under the pointer; hides over the empty rest and beside the parts:
        // 7 places of the first choice → "1st choice: 7"
        private void UpdateHover()
        {
            if (_hoverPosition is { } position)
            {
                double x = position.X - 1; // inside the 1 px frame
                foreach (var part in _drawn)
                {
                    if (x < part.Start || x > part.End) continue;
                    _hoverLabel.Show(position, $"{part.Part.Label}: {part.Part.Count.ToString(CultureInfo.CurrentCulture)}", part.Color);
                    return;
                }
            }
            _hoverLabel.Hide();
        }


        // === track and overflow track ===

        // gives the track and the overflow track their widths:
        // - nothing past the whole: the track takes the room alone
        // - nothing in the whole: the overflow track takes the room alone
        // - both: they share the room less OverflowGap, each as long as its count:
        //   20 in the whole, 5 past it, a room of 504 → track 400, overflow track 100
        // (a track narrower than 2 is hidden)
        private void SizeBars()
        {
            double room = BarArea.ActualWidth;
            int inside = Sum(Parts);
            int past = Sum(Overflow);
            double first = room, second = 0;
            if (past > 0)
            {
                double bars = inside > 0 ? Math.Max(0, room - OverflowGap) : room;
                first = inside > 0 ? Math.Round(bars * inside / (inside + past)) : 0;
                second = bars - first;
            }

            Track.Width = first;
            Track.Visibility = first >= 2 ? Visibility.Visible : Visibility.Collapsed;
            OverflowTrack.Width = second;
            OverflowTrack.Margin = new Thickness(first >= 2 ? first + OverflowGap : 0, 0, 0, 0);
            OverflowTrack.Visibility = second >= 2 ? Visibility.Visible : Visibility.Collapsed;
            Rebuild();
        }

        // the places of parts; a count below 0 counts as 0
        private static int Sum(IReadOnlyList<ChoicePart>? parts) => parts == null ? 0 : parts.Sum(part => Math.Max(0, part.Count));

        // draws the parts into the track and the overflow track and builds the legend again;
        // keeps where every part lies, for the hover label
        private void Rebuild()
        {
            IReadOnlyList<ChoicePart> parts = Parts ?? Array.Empty<ChoicePart>();
            IReadOnlyList<ChoicePart> overflow = Overflow ?? Array.Empty<ChoicePart>();
            bool isDark = ActualTheme == ElementTheme.Dark;
            double first = double.IsNaN(Track.Width) ? 0 : Track.Width;
            double second = double.IsNaN(OverflowTrack.Width) ? 0 : OverflowTrack.Width;
            _drawn = ChoiceBarParts.Fill(PartsPanel, parts, Math.Max(0, first - 2), isDark);

            // the parts past the whole, placed after the gap for the hover
            double offset = Track.Visibility == Visibility.Visible ? first + OverflowGap : 0;
            foreach (var part in ChoiceBarParts.Fill(OverflowParts, overflow, Math.Max(0, second - 2), isDark))
                _drawn.Add((part.Start + offset, part.End + offset, part.Part, part.Color));

            RebuildLegend([.. parts, .. overflow], isDark);
            UpdateHover();
        }


        // === legend ===

        // builds a legend entry per part: its color, its name secondary, its value primary
        private void RebuildLegend(IReadOnlyList<ChoicePart> parts, bool isDark)
        {
            LegendPanel.Children.Clear();
            var caption = (Style)Application.Current.Resources["CaptionTextBlockStyle"];
            var label = (Style)Resources["LegendLabelStyle"];

            foreach (ChoicePart part in parts)
            {
                var swatch = new Border
                {
                    Width = SwatchSize,
                    Height = SwatchSize,
                    Margin = new Thickness(0, 0, 2, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(2)
                };
                if (part.Kind == ChoicePart.NotAllocated) // the empty rest: the fill and the frame of the track
                {
                    swatch.Style = (Style)Resources["EmptySwatchStyle"];
                }
                else
                {
                    swatch.Background = ChoiceBarParts.AreaBrush(part.Kind, isDark);
                    swatch.BorderBrush = ChoiceBarParts.EdgeBrush(part.Kind, isDark);
                }

                var entry = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                entry.Children.Add(swatch);
                entry.Children.Add(new TextBlock { Style = label, Text = part.Label });
                entry.Children.Add(new TextBlock { Style = caption, Text = part.Count.ToString(CultureInfo.CurrentCulture) });
                LegendPanel.Children.Add(entry);
            }
        }
    }
}
