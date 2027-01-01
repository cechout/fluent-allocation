using Windows.Foundation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // the cells of a row, or the column titles, side by side at the column widths of their table;
    // child n is column n
    public sealed partial class DataTableCellsPanel : Panel
    {
        public DataTable? Owner { get; set; }

        // lays the cells out again for new column widths; the arrange is invalidated too, since the total, and so the
        // size measured, often stays the same
        public void Relayout()
        {
            InvalidateMeasure();
            InvalidateArrange();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double x = 0;
            for (int index = 0; index < Children.Count; index++)
            {
                double width = Owner?.ColumnWidth(index) ?? 0;
                Children[index].Measure(new Size(width, availableSize.Height));
                x += width;
            }
            return new Size(x, double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double x = 0;
            for (int index = 0; index < Children.Count; index++)
            {
                double width = Owner?.ColumnWidth(index) ?? 0;
                Children[index].Arrange(new Rect(x, 0, width, finalSize.Height));
                x += width;
            }
            return finalSize;
        }
    }
}
