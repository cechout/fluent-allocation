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

        // the colors after the first choice, which takes the accent; first cut
        private static readonly Color[] LaterChoices =
        [
            Color.FromArgb(255, 0x6B, 0x69, 0xD6), // indigo
            Color.FromArgb(255, 0xF7, 0x63, 0x0C), // orange
            Color.FromArgb(255, 0xB1, 0x46, 0xC2), // purple
            Color.FromArgb(255, 0x10, 0x89, 0x3E), // green
            Color.FromArgb(255, 0xE3, 0x00, 0x8C) // pink
        ];
        private static readonly Color FreeSeatColor = Color.FromArgb(255, 0xE8, 0xB0, 0x00); // yellow, set apart from the wishes and the empty track; first cut


        // === colors ===

        // the first choice in the accent as an accent fill has it in the theme, the later ones from the list, the
        // drawn free seats yellow
        public static Color ColorOf(int kind, bool isDark)
        {
            if (kind == 0) return (Color)Application.Current.Resources[isDark ? "SystemAccentColorLight2" : "SystemAccentColorDark1"];
            if (kind == ChoicePart.FreeSeat) return FreeSeatColor;
            return LaterChoices[Math.Max(0, kind - 1) % LaterChoices.Length];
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
