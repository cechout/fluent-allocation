using System;
using System.Collections.Generic;
using System.Linq;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace FluentAllocation.Controls
{
    // the parts of a choice bar, drawn like the area of a graph:
    // each part filled in its color at a low alpha and closed off on the right by a line in the same color;
    // the empty rest (the places nobody got) has neither, so the track shows through
    //
    // a bar cell draws its parts with it, and a reason box takes the fill of its choice from it
    internal static class ChoiceBarParts
    {
        // === constants ===

        public const double TrackCornerRadius = 4;
        private const byte AreaAlpha = 35; // the fill of a part that is no choice, as the area under a graph
        private const byte EdgeAlpha = 204; // the line that closes such a part off

        // --- choices ---
        // steps of one hue, the first the strongest and every one after it paler, so their order reads without a legend
        // and any number of them fits;
        // one value for both themes (first cut)
        private static readonly Color ChoiceColor = Color.FromArgb(255, 0x58, 0xA8, 0xFE); // blue
        private const double ChoiceFade = 0.6; // the strength of a choice against the one before it
        private const double FirstAreaAlpha = 110; // the fill of the first choice; the steps fade toward the least
        private const double LeastAreaAlpha = 18;
        private const double FirstEdgeAlpha = 230; // the closing line of the first choice
        private const double LeastEdgeAlpha = 70;

        // violet, apart from the blue of the wishes and the yellow of by hand; its fill is FreeSeatFillBrush
        private static readonly Color FreeSeatColor = Color.FromArgb(255, 0xBA, 0x93, 0xFB);

        // enough and not enough, on the lightness of the palette: its green, and a red beside its coral
        private static readonly Color CoveredColor = Color.FromArgb(255, 0x4F, 0xCE, 0x74);
        private static readonly Color MissingColor = Color.FromArgb(255, 0xF0, 0x67, 0x6A);

        private static readonly Color ByHandColor = Color.FromArgb(255, 0xFC, 0xE1, 0x00); // yellow; its fill is ByHandFillBrush, as in the cell


        // === colors ===

        // the color of a kind, the same in both themes:
        // - a choice: the one blue
        // - a free seat: violet
        // - by hand: yellow
        // - Covered and Missing: green and red
        public static Color ColorOf(int kind, bool isDark)
        {
            if (kind == ChoicePart.FreeSeat) return FreeSeatColor;
            if (kind == ChoicePart.Missing) return MissingColor;
            if (kind == ChoicePart.Covered) return CoveredColor;
            if (kind == ChoicePart.ByHand) return ByHandColor;
            return ChoiceColor;
        }

        // the fill of a kind:
        // - a choice: its color as strong as its step (see Step)
        // - by hand and a free seat: their fill brushes of the theme, as in a cell
        // - anything else: its color at AreaAlpha
        public static SolidColorBrush AreaBrush(int kind, bool isDark)
        {
            if (kind == ChoicePart.ByHand && ThemeBrush("ByHandFillBrush", isDark) is SolidColorBrush byHand) return byHand;
            if (kind == ChoicePart.FreeSeat && ThemeBrush("FreeSeatFillBrush", isDark) is SolidColorBrush free) return free;
            return Brush(ColorOf(kind, isDark), kind >= 0 ? Step(kind, FirstAreaAlpha, LeastAreaAlpha) : AreaAlpha);
        }

        // the closing line of a kind: a choice as strong as its step, anything else at EdgeAlpha
        public static SolidColorBrush EdgeBrush(int kind, bool isDark) => Brush(ColorOf(kind, isDark), kind >= 0 ? Step(kind, FirstEdgeAlpha, LeastEdgeAlpha) : EdgeAlpha);

        // the alpha of a choice: the first choice at first, every later one ChoiceFade of the way left toward least:
        // fill of the 1st choice → 110
        // fill of the 2nd choice → 18 + (110 - 18) × 0.6  = 73
        // fill of the 3rd choice → 18 + (110 - 18) × 0.36 = 51
        private static byte Step(int choice, double first, double least) => (byte)Math.Round(least + (first - least) * Math.Pow(ChoiceFade, choice));

        private static SolidColorBrush Brush(Color color, byte alpha) => new(Color.FromArgb(alpha, color.R, color.G, color.B));

        // a brush of the theme dictionaries of the app, for the theme a part is drawn in
        private static SolidColorBrush? ThemeBrush(string key, bool isDark) =>
            Application.Current.Resources.ThemeDictionaries.TryGetValue(isDark ? "Default" : "Light", out object? found)
            && found is ResourceDictionary theme && theme.TryGetValue(key, out object? brush) ? brush as SolidColorBrush : null;


        // === drawing ===

        // draws the parts side by side into the panel, each as wide as its share of the sum;
        // returns the drawn parts with their inner x from and to, for a hover label
        // - the edges are rounded cumulatively, so the widths never drift from the sum:
        //   counts 1, 1, 1 in a width of 10 → edges 3, 7, 10 = widths 3, 4, 3
        // - only a part at an end of the track rounds off with its corner
        // - the empty rest takes its width without a fill or a line, and is not among the drawn parts
        public static List<(double Start, double End, ChoicePart Part, Color Color)> Fill(StackPanel panel, IReadOnlyList<ChoicePart> parts, double innerWidth, bool isDark)
        {
            panel.Children.Clear();
            var drawn = new List<(double, double, ChoicePart, Color)>();
            double total = parts.Sum(part => Math.Max(0, part.Count));
            if (total <= 0 || innerWidth <= 0) return drawn;

            double radius = TrackCornerRadius - 1; // inside the 1 px frame
            double edge = 0;
            double start = 0;
            foreach (ChoicePart part in parts)
            {
                edge += Math.Max(0, part.Count);
                double end = Math.Round(innerWidth * edge / total);
                double width = end - start;
                if (part.Kind != ChoicePart.NotAllocated && width >= 1)
                {
                    Color color = ColorOf(part.Kind, isDark);
                    double startRadius = start == 0 ? radius : 0;
                    double endRadius = Math.Clamp(radius - (innerWidth - end), 0, radius);
                    panel.Children.Add(new Border
                    {
                        Width = width,
                        Background = AreaBrush(part.Kind, isDark),
                        BorderBrush = EdgeBrush(part.Kind, isDark),
                        BorderThickness = new Thickness(0, 0, 1, 0),
                        CornerRadius = new CornerRadius(startRadius, endRadius, endRadius, startRadius)
                    });
                    drawn.Add((start, end, part, color));
                }
                else if (width > 0)
                {
                    panel.Children.Add(new Border { Width = width });
                }
                start = end;
            }
            return drawn;
        }
    }
}
