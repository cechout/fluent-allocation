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
    // each part filled in its color at a low alpha and closed off on the right by a line in the same color; the empty
    // rest (the places nobody got) has neither, so the track shows through
    internal static class ChoiceBarParts
    {
        // === fields ===

        public const double TrackCornerRadius = 4;
        private const byte AreaAlpha = 35; // the fill of a part, as the area under a graph
        private const byte EdgeAlpha = 204; // the line that closes a part off

        // the colors of the choices from the first on, all close in perceived lightness and about as strong, so no
        // part stands out; one value for both themes
        private static readonly Color[] Choices =
        [
            Color.FromArgb(255, 0x58, 0xA8, 0xFE), // blue
            Color.FromArgb(255, 0xBA, 0x93, 0xFB), // violet
            Color.FromArgb(255, 0xEC, 0x78, 0x5B), // coral
            Color.FromArgb(255, 0xE2, 0x74, 0xAB), // pink
            Color.FromArgb(255, 0x4F, 0xCE, 0x74), // green
            Color.FromArgb(255, 0x05, 0xB3, 0xC1), // teal
            Color.FromArgb(255, 0xA9, 0xBD, 0x40) // lime
        ];
        private static readonly Color FreeSeatColor = Color.FromArgb(255, 0xE7, 0xAC, 0x2A); // amber, on the same lightness, set apart from the wishes
        // enough and not enough, on the lightness of the palette: its green, and a red beside its coral
        private static readonly Color CoveredColor = Color.FromArgb(255, 0x4F, 0xCE, 0x74);
        private static readonly Color MissingColor = Color.FromArgb(255, 0xF0, 0x67, 0x6A);
        private static readonly Color ByHandColor = Color.FromArgb(255, 0x05, 0xB3, 0xC1); // teal, an option set by hand outside the wishes


        // === colors ===

        // each choice from the list, the drawn free seats amber; the same in both themes
        public static Color ColorOf(int kind, bool isDark)
        {
            if (kind == ChoicePart.FreeSeat) return FreeSeatColor;
            if (kind == ChoicePart.Missing) return MissingColor;
            if (kind == ChoicePart.Covered) return CoveredColor;
            if (kind == ChoicePart.ByHand) return ByHandColor;
            return Choices[Math.Max(0, kind) % Choices.Length];
        }

        public static SolidColorBrush AreaBrush(Color color) => new(Color.FromArgb(AreaAlpha, color.R, color.G, color.B));

        public static SolidColorBrush EdgeBrush(Color color) => new(Color.FromArgb(EdgeAlpha, color.R, color.G, color.B));


        // === drawing ===

        // the parts side by side in the panel, each as wide as its share of the sum; the edges are rounded
        // cumulatively so the widths never drift from the sum, and only a part at an end of the track rounds off with
        // its corner; returns the drawn parts with their inner x from and to, for a hover label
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
                        Background = AreaBrush(color),
                        BorderBrush = EdgeBrush(color),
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
