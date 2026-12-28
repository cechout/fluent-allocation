using System;
using System.Collections.Generic;
using System.Globalization;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace FluentAllocation.Controls
{
    // the choice bar:
    // the places of a result split by the wish they were granted for, drawn like a graph card: the track the card, a
    // part the area fill of a graph closed off by its line, the places nobody got the empty rest
    // the status row names the whole and carries its sum gray at the right, where a graph card has its y-max; every
    // part with its color and value stands under the bar, wrapping in a narrow view
    public sealed partial class ChoiceBar : UserControl
    {
        // === fields ===

        private const double BarHeight = 40; // a graph card
        private const double TitleInset = 7.4; // the title of a graph card
        private const double ValueInset = 7.4;
        private const double TextGap = 4; // the text box above and below the bar, as from a graph card title to its graph
        private const double SwatchSize = 8; // the color of a part in the legend

        private readonly BarHoverLabel _hoverLabel;
        private List<(double Start, double End, ChoicePart Part, Windows.UI.Color Color)> _drawn = [];
        private Point? _hoverPosition; // the pointer over the track, null while it is elsewhere


        public ChoiceBar()
        {
            InitializeComponent();
            _hoverLabel = new BarHoverLabel(HoverCanvas);
            ActualThemeChanged += (_, _) => Rebuild();
        }


        // === dependency properties ===

        public IReadOnlyList<ChoicePart> Parts
        {
            get => (IReadOnlyList<ChoicePart>)GetValue(PartsProperty);
            set => SetValue(PartsProperty, value);
        }
        public static readonly DependencyProperty PartsProperty =
            DependencyProperty.Register(nameof(Parts), typeof(IReadOnlyList<ChoicePart>), typeof(ChoiceBar),
                new PropertyMetadata(null, (d, _) => ((ChoiceBar)d).Rebuild()));

        public string Title
        {
            get => (string)GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }
        public static readonly DependencyProperty TitleProperty =
            DependencyProperty.Register(nameof(Title), typeof(string), typeof(ChoiceBar), new PropertyMetadata(string.Empty));

        public string TotalText
        {
            get => (string)GetValue(TotalTextProperty);
            set => SetValue(TotalTextProperty, value);
        }
        public static readonly DependencyProperty TotalTextProperty =
            DependencyProperty.Register(nameof(TotalText), typeof(string), typeof(ChoiceBar), new PropertyMetadata(string.Empty));


        // === function bindings ===

        private double GetBarHeight() => BarHeight;
        private CornerRadius GetTrackCornerRadius() => new(ChoiceBarParts.TrackCornerRadius);
        private Thickness GetStatusRowMargin() => new(0, 0, 0, TextGap - 1);
        private Thickness GetTitleInset() => new(TitleInset, 0, 0, 0);
        private Thickness GetValueInset() => new(0, 0, ValueInset, 0);
        private Thickness GetLegendMargin() => new(TitleInset, TextGap, ValueInset, 0);


        // === hover ===

        private void Track_SizeChanged(object sender, SizeChangedEventArgs e) => Rebuild();

        private void Track_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            _hoverPosition = e.GetCurrentPoint(HoverCanvas).Position;
            UpdateHover();
        }

        private void Track_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _hoverPosition = null;
            UpdateHover();
        }

        // the name and value of the part under the pointer ("1st choice: 7"); none over the empty rest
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


        // === drawing ===

        private void Rebuild()
        {
            IReadOnlyList<ChoicePart> parts = Parts ?? Array.Empty<ChoicePart>();
            bool isDark = ActualTheme == ElementTheme.Dark;
            _drawn = ChoiceBarParts.Fill(PartsPanel, parts, Math.Max(0, Track.ActualWidth - 2), isDark);
            RebuildLegend(parts, isDark);
            UpdateHover();
        }

        // one entry per part: its color, its name secondary, its value primary
        private void RebuildLegend(IReadOnlyList<ChoicePart> parts, bool isDark)
        {
            LegendPanel.Children.Clear();
            var caption = (Style)Application.Current.Resources["CaptionTextBlockStyle"];
            var secondary = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];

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
                if (part.Kind == ChoicePart.NotAllocated)
                {
                    swatch.Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"];
                    swatch.BorderBrush = (Brush)Application.Current.Resources["ControlStrokeColorSecondaryBrush"];
                }
                else
                {
                    Windows.UI.Color color = ChoiceBarParts.ColorOf(part.Kind, isDark);
                    swatch.Background = ChoiceBarParts.AreaBrush(color);
                    swatch.BorderBrush = ChoiceBarParts.EdgeBrush(color);
                }

                var entry = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                entry.Children.Add(swatch);
                entry.Children.Add(new TextBlock { Style = caption, Foreground = secondary, Text = part.Label });
                entry.Children.Add(new TextBlock { Style = caption, Text = part.Count.ToString(CultureInfo.CurrentCulture) });
                LegendPanel.Children.Add(entry);
            }
        }
    }
}
