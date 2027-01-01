using System;
using Windows.Foundation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // a text with an icon right behind it (a column title with its sort arrow):
    // the icon keeps its size and the text gets what is left,
    // so a long text trims while a short one keeps the icon next to it
    // (a Grid of an Auto and a star column cannot do both)
    public sealed partial class TrailingIconPanel : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            if (Children.Count < 2) return MeasureFirst(availableSize);

            UIElement text = Children[0];
            UIElement icon = Children[1];
            icon.Measure(availableSize);
            double iconWidth = icon.Visibility == Visibility.Visible ? icon.DesiredSize.Width : 0;
            text.Measure(new Size(Math.Max(0, availableSize.Width - iconWidth), availableSize.Height));
            return new Size(text.DesiredSize.Width + iconWidth, Math.Max(text.DesiredSize.Height, icon.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (Children.Count < 2)
            {
                if (Children.Count == 1) Children[0].Arrange(new Rect(new Point(0, 0), finalSize));
                return finalSize;
            }

            UIElement text = Children[0];
            UIElement icon = Children[1];
            double iconWidth = icon.Visibility == Visibility.Visible ? icon.DesiredSize.Width : 0;
            double textWidth = Math.Min(text.DesiredSize.Width, Math.Max(0, finalSize.Width - iconWidth));
            text.Arrange(new Rect(0, 0, textWidth, finalSize.Height));
            icon.Arrange(new Rect(textWidth, 0, iconWidth, finalSize.Height));
            return finalSize;
        }

        // with one child or none, the panel is as large as that child
        private Size MeasureFirst(Size availableSize)
        {
            if (Children.Count == 0) return new Size(0, 0);
            Children[0].Measure(availableSize);
            return Children[0].DesiredSize;
        }
    }
}
