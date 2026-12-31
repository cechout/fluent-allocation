using System;
using System.ComponentModel;
using System.Linq;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;
using FluentAllocation.ViewModels;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace FluentAllocation.Controls
{
    // one cell of a DataTable row; reused for another cell when its row is recycled, so it follows its cell by hand
    public sealed partial class DataTableCell : UserControl
    {
        private const double BoxInset = 4; // the fill of a cell from its edges, and so the squares of a seats cell
        private const double GlyphRoom = 18; // a 12 glyph and 6 to the text; first cut

        private TableCell? _cell;
        private bool _pointerOver;
        private bool _pressed;
        private bool _marked;

        public DataTableCell()
        {
            InitializeComponent();
            Label.Margin = new Thickness(DataTable.TextInset, 0, DataTable.TextInset, 0);
            Label.FontSize = DataTable.TextSize;
            EmptyLabel.FontSize = DataTable.TextSize;
            BarArea.Margin = Label.Margin;
            SeatsArea.Margin = new Thickness(BoxInset, 0, BoxInset, 0);
            BarLabel.FontSize = DataTable.TextSize;
            BarTrack.Height = BarHeight;
            OverflowTrack.Height = BarHeight;
            ActualThemeChanged += (_, _) => DrawBar();
            Label.IsTextTrimmedChanged += (_, _) => UpdateToolTip();
        }

        private const double BarHeight = 20; // the track of a bar cell; first cut
        private const double OverflowGap = 4; // between a bar and its overflow bar; first cut (2 or 4)
        private static readonly TextBlock BarMeasurer = new() { FontSize = DataTable.TextSize };

        public void Show(TableCell? cell, TableColumn? column)
        {
            bool right = column?.IsNumber == true && SettingsService.Instance.NumberAlignment == NumberAlignment.Right;
            Label.HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            EmptyLabel.HorizontalAlignment = Label.HorizontalAlignment;
            VisualStateManager.GoToState(this, column?.IsReadOnly == true ? "Counted" : "Typed", false);

            if (ReferenceEquals(cell, _cell)) return;

            // a cell element the repeater moves away from under the pointer gets no PointerExited; given another
            // cell, it starts without hover, press and mark
            _pointerOver = _pressed = _marked = false;
            UpdatePointer();
            if (_cell != null) _cell.PropertyChanged -= Cell_PropertyChanged;
            _cell = cell;
            if (_cell != null) _cell.PropertyChanged += Cell_PropertyChanged;
            Update();
        }

        private void Cell_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Update();

        private void Cell_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            _pointerOver = true;
            UpdatePointer();
        }

        private void Cell_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _pointerOver = _pressed = false;
            UpdatePointer();
        }

        // marks the press only; the table handles it for the cells
        private void Cell_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            _pressed = true;
            UpdatePointer();
        }

        // a cell that stands alone, outside a table, gets its release itself
        private void Cell_PointerReleased(object sender, PointerRoutedEventArgs e) => Release(true);

        // the table captures the pointer on a press, so the release reaches the cell through the table, with
        // whether the pointer is over it now
        public void Release(bool pointerOver)
        {
            _pressed = false;
            _pointerOver = pointerOver;
            UpdatePointer();
        }

        // the current cell of the table
        public void SetMarked(bool marked)
        {
            if (_marked == marked) return;
            _marked = marked;
            UpdatePointer();
        }

        private void UpdatePointer()
        {
            string state = _pressed ? "Pressed" : _marked ? (_pointerOver ? "MarkedPointerOver" : "Marked") : _pointerOver ? "PointerOver" : "Normal";
            VisualStateManager.GoToState(this, state, false);
        }

        private void Update()
        {
            Label.Text = _cell?.Text ?? string.Empty;
            bool glyph = _cell?.Glyph != null;
            LeadGlyph.Glyph = _cell?.Glyph ?? string.Empty;
            LeadGlyph.Visibility = glyph ? Visibility.Visible : Visibility.Collapsed;
            LeadGlyph.Margin = new Thickness(DataTable.TextInset, 0, 0, 0);
            Label.Margin = new Thickness(DataTable.TextInset + (glyph ? GlyphRoom : 0), 0, DataTable.TextInset, 0);
            bool isBar = _cell is BarCell;
            bool isSeats = _cell is SeatsCell;
            Label.Visibility = isBar || isSeats ? Visibility.Collapsed : Visibility.Visible;
            SeatsArea.Visibility = isSeats ? Visibility.Visible : Visibility.Collapsed;
            SeatsArea.Seats = (_cell as SeatsCell)?.Seats;
            EmptyLabel.Margin = Label.Margin;
            EmptyLabel.Visibility = !isBar && _cell != null && Label.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            BarArea.Visibility = isBar ? Visibility.Visible : Visibility.Collapsed;
            BarLabel.Text = Label.Text;
            SizeBar();
            DrawBar();
            VisualStateManager.GoToState(this, _cell?.Severity switch
            {
                CellSeverity.Error => "Error",
                CellSeverity.Warning => "Warning",
                CellSeverity.Marked => "SetApart",
                CellSeverity.Drawn => "FreeSeat",
                CellSeverity.Granted => "Granted",
                _ => "NoProblem"
            }, false);
            UpdateToolTip();
        }

        // the parts of a bar; otherwise the whole text while it is cut short, and what is wrong with the cell
        private void UpdateToolTip()
        {
            string? full = Label.IsTextTrimmed && Label.Text.Length > 0 ? Label.Text : null;
            string? tip = _cell is BarCell bar ? PartsText(bar) : full != null && _cell?.Problem != null ? $"{full}\n{_cell.Problem}" : full ?? _cell?.Problem;
            ToolTipService.SetToolTip(this, tip);
        }

        private void BarTrack_SizeChanged(object sender, SizeChangedEventArgs e) => DrawBar();

        private void BarArea_SizeChanged(object sender, SizeChangedEventArgs e) => SizeBar();

        // the text in the room of the widest text of the column, the bars their share of what is left: the whole first,
        // then after a gap what goes past it, each as long as its count
        private void SizeBar()
        {
            if (_cell is not BarCell bar) return;
            BarMeasurer.Text = bar.WidestText;
            BarMeasurer.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            double label = Math.Ceiling(BarMeasurer.DesiredSize.Width);
            BarLabelColumn.Width = new GridLength(label);
            double room = Math.Max(0, BarArea.ActualWidth - label - BarArea.ColumnSpacing);
            double length = Math.Round(room * Math.Clamp(bar.Share, 0, 1));

            int inside = bar.Parts.Sum(part => Math.Max(0, part.Count));
            int past = bar.Overflow.Sum(part => Math.Max(0, part.Count));
            double first = length, second = 0;
            if (past > 0)
            {
                double bars = inside > 0 ? Math.Max(0, length - OverflowGap) : length;
                first = inside > 0 ? Math.Round(bars * inside / (inside + past)) : 0;
                second = bars - first;
            }

            BarTrack.Width = first;
            BarTrack.Visibility = first >= 2 ? Visibility.Visible : Visibility.Collapsed;
            OverflowTrack.Width = second;
            OverflowTrack.Margin = new Thickness(first >= 2 ? first + OverflowGap : 0, 0, 0, 0);
            OverflowTrack.Visibility = second >= 2 ? Visibility.Visible : Visibility.Collapsed;
            DrawOverflow();
        }

        private void DrawBar()
        {
            double inner = Math.Max(0, BarTrack.ActualWidth - 2);
            if (_cell is BarCell bar) ChoiceBarParts.Fill(BarParts, bar.Parts, inner, ActualTheme == ElementTheme.Dark);
            else BarParts.Children.Clear();
            DrawOverflow();
        }

        private void DrawOverflow()
        {
            if (_cell is BarCell { Overflow.Count: > 0 } bar && OverflowTrack.Width >= 2)
                ChoiceBarParts.Fill(OverflowParts, bar.Overflow, OverflowTrack.Width - 2, ActualTheme == ElementTheme.Dark);
            else OverflowParts.Children.Clear();
        }

        // every part with a value, one per line ("1st choice: 2"), the parts past the whole after them
        private static string? PartsText(BarCell bar)
        {
            string text = string.Join("\n", bar.Parts.Concat(bar.Overflow).Where(part => part.Count > 0).Select(part => $"{part.Label}: {part.Count}"));
            return text.Length == 0 ? null : text;
        }
    }
}
