using System;
using Windows.Foundation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // the value of a value tile and its unit:
    // - the unit stands beside the value, on its baseline, while it fits there whole
    // - else it stands on the line under the value, and wraps only when even that line is too narrow
    // so a narrow tile never breaks "of 24" into a word per line
    public sealed partial class TileValuePanel : Panel
    {
        // === fields ===

        public double Gap { get; set; } = 4; // between the value and the unit beside it
        public double BaselineShift { get; set; } // lifts the smaller unit onto the baseline of the value

        private bool _beside; // the unit fits beside the value, as last measured


        // === layout ===

        // measures the value and decides whether the unit fits beside it;
        // the first child is the value, the second the unit
        protected override Size MeasureOverride(Size availableSize)
        {
            if (Children.Count == 0) return new Size();
            UIElement value = Children[0];
            value.Measure(availableSize);
            if (Children.Count < 2) return value.DesiredSize;

            UIElement unit = Children[1];
            unit.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double whole = value.DesiredSize.Width + Gap + unit.DesiredSize.Width;
            _beside = whole <= availableSize.Width;
            if (_beside) return new Size(whole, Math.Max(value.DesiredSize.Height, unit.DesiredSize.Height + BaselineShift));

            unit.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            return new Size(Math.Max(value.DesiredSize.Width, unit.DesiredSize.Width), value.DesiredSize.Height + unit.DesiredSize.Height);
        }

        // places the unit beside the value, lifted by BaselineShift, or under it over the whole width
        protected override Size ArrangeOverride(Size finalSize)
        {
            if (Children.Count == 0) return finalSize;
            UIElement value = Children[0];
            if (Children.Count < 2)
            {
                value.Arrange(new Rect(0, 0, value.DesiredSize.Width, value.DesiredSize.Height));
                return finalSize;
            }

            UIElement unit = Children[1];
            if (_beside)
            {
                double bottom = Math.Max(value.DesiredSize.Height, unit.DesiredSize.Height + BaselineShift);
                value.Arrange(new Rect(0, bottom - value.DesiredSize.Height, value.DesiredSize.Width, value.DesiredSize.Height));
                unit.Arrange(new Rect(value.DesiredSize.Width + Gap, bottom - BaselineShift - unit.DesiredSize.Height, unit.DesiredSize.Width, unit.DesiredSize.Height));
            }
            else
            {
                value.Arrange(new Rect(0, 0, value.DesiredSize.Width, value.DesiredSize.Height));
                unit.Arrange(new Rect(0, value.DesiredSize.Height, finalSize.Width, unit.DesiredSize.Height));
            }
            return finalSize;
        }
    }
}
