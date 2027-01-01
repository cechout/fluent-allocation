using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace FluentAllocation.Controls
{
    // the cells of a SheetPreview, placed by Grid.Row and Grid.Column:
    // - every row and column starts as tall and wide as its largest cell
    // - a wider space widens the value columns, the narrowest first, so they even out as Excel columns do;
    //   column 0, the row numbers, keeps its width
    // - a narrower space shrinks the whole worksheet evenly, the way a Viewbox would
    public sealed partial class SheetGrid : Panel
    {
        // === fields ===

        private readonly ScaleTransform _shrink = new(); // scales the drawing down while the space is narrower than the worksheet

        // --- natural sizes, from the last measure ---
        private double[] _columnWidths = [];
        private double[] _rowHeights = [];
        private double _naturalWidth;
        private double _naturalHeight;


        // === layout ===

        // measures every cell at the size it wants: each column as wide and each row as tall as its largest cell;
        // asks for the whole worksheet, scaled down where the space is narrower
        protected override Size MeasureOverride(Size availableSize)
        {
            int columnCount = 0;
            int rowCount = 0;
            foreach (FrameworkElement cell in Children.Cast<FrameworkElement>())
            {
                columnCount = Math.Max(columnCount, Grid.GetColumn(cell) + 1);
                rowCount = Math.Max(rowCount, Grid.GetRow(cell) + 1);
            }

            _columnWidths = new double[columnCount];
            _rowHeights = new double[rowCount];
            foreach (FrameworkElement cell in Children.Cast<FrameworkElement>())
            {
                cell.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                int column = Grid.GetColumn(cell);
                int row = Grid.GetRow(cell);
                _columnWidths[column] = Math.Max(_columnWidths[column], cell.DesiredSize.Width);
                _rowHeights[row] = Math.Max(_rowHeights[row], cell.DesiredSize.Height);
            }

            _naturalWidth = _columnWidths.Sum();
            _naturalHeight = _rowHeights.Sum();

            double scale = ScaleFor(availableSize.Width);
            return new Size(_naturalWidth * scale, _naturalHeight * scale);
        }

        // places every cell in its row and column: the value columns widened in a wider space, the drawing scaled down
        // in a narrower one
        protected override Size ArrangeOverride(Size finalSize)
        {
            double scale = ScaleFor(finalSize.Width);
            double[] widths = scale < 1 ? _columnWidths : Widened(_columnWidths, finalSize.Width);

            // shrinking lays the cells out at their natural size and scales the drawing, not the layout
            _shrink.ScaleX = scale;
            _shrink.ScaleY = scale;
            RenderTransform = scale < 1 ? _shrink : null;

            double[] left = Offsets(widths);
            double[] top = Offsets(_rowHeights);
            foreach (FrameworkElement cell in Children.Cast<FrameworkElement>())
            {
                int column = Grid.GetColumn(cell);
                int row = Grid.GetRow(cell);
                cell.Arrange(new Rect(left[column], top[row], widths[column], _rowHeights[row]));
            }

            return scale < 1 ? new Size(finalSize.Width, _naturalHeight * scale) : new Size(finalSize.Width, _naturalHeight);
        }


        // === helpers ===

        // the factor that shrinks the worksheet to width; 1 where it fits:
        // a worksheet 400 wide in a width of 300 → 0.75
        private double ScaleFor(double width)
        {
            return width < _naturalWidth ? width / _naturalWidth : 1;
        }

        // the value columns raised to one common width until they fill the space; wider ones keep their own:
        // 30, 40, 60, 100 in a width of 260 → 30, 65, 65, 100
        private static double[] Widened(double[] natural, double width)
        {
            double[] widths = (double[])natural.Clone();
            if (natural.Length < 2 || width <= natural.Sum()) return widths;

            double[] values = natural.Skip(1).OrderBy(w => w).ToArray();
            double budget = width - natural[0];
            double level = 0;
            for (int raised = 1; raised <= values.Length; raised++)
            {
                level = (budget - values.Skip(raised).Sum()) / raised;
                if (raised == values.Length || level <= values[raised]) break;
            }

            for (int column = 1; column < widths.Length; column++) widths[column] = Math.Max(natural[column], level);
            return widths;
        }

        // where each row or column starts, the sum of the sizes before it:
        // 30, 65, 65 → 0, 30, 95
        private static double[] Offsets(double[] sizes)
        {
            double[] offsets = new double[sizes.Length];
            for (int i = 1; i < sizes.Length; i++) offsets[i] = offsets[i - 1] + sizes[i - 1];
            return offsets;
        }
    }
}
