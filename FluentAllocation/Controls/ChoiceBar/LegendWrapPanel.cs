using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace FluentAllocation.Controls
{
    // the legend of a bar:
    // its legend entries left to right, wrapping onto the next line when the room runs out
    public sealed partial class LegendWrapPanel : Panel
    {
        public double HorizontalSpacing { get; set; } = 16; // between two legend entries on a line
        public double VerticalSpacing { get; set; } = 2; // between two lines

        protected override Size MeasureOverride(Size availableSize)
        {
            return Arrange(availableSize.Width, place: false);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Arrange(finalSize.Width, place: true);
            return finalSize;
        }

        // lays the legend entries out in lines and returns the size they take;
        // with place false it measures them and places none
        private Size Arrange(double width, bool place)
        {
            double x = 0, y = 0, lineHeight = 0, widest = 0;
            foreach (UIElement child in Children)
            {
                if (!place) child.Measure(new Size(width, double.PositiveInfinity));
                Size size = child.DesiredSize;
                if (x > 0 && x + size.Width > width)
                {
                    x = 0;
                    y += lineHeight + VerticalSpacing;
                    lineHeight = 0;
                }
                if (place) child.Arrange(new Rect(x, y, size.Width, size.Height));
                widest = Math.Max(widest, x + size.Width);
                x += size.Width + HorizontalSpacing;
                lineHeight = Math.Max(lineHeight, size.Height);
            }
            return new Size(double.IsInfinity(width) ? widest : Math.Min(widest, width), y + lineHeight);
        }
    }
}
