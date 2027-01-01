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
    // a cell of the data table:
    // - text: with a lead glyph before it, or the dash in its place while the cell is empty
    // - bar cell: a small bar of parts, its text beside it
    // - seats cell: the seat squares of an option
    // - cell box: the fill of a problem or of an outcome
    // - subtle fill: hover, press and the mark of the current cell
    //
    // reused for another cell when its row is recycled, so it follows its cell by hand
    public sealed partial class DataTableCell : UserControl
    {
        private const double GlyphRoom = 18; // the room of a lead glyph: the 12 glyph + 6 to the text = 18 (first cut)

        private TableCell? _cell; // the cell of the model shown right now
        private bool _pointerOver;
        private bool _pressed;
        private bool _marked; // the cell is the current cell of its table

        public DataTableCell()
        {
            InitializeComponent();
            Label.Margin = new Thickness(DataTable.TextInset, 0, DataTable.TextInset, 0);
            Label.FontSize = DataTable.TextSize;
            EmptyLabel.FontSize = DataTable.TextSize;
            BarArea.Margin = Label.Margin;
            SeatsArea.Margin = Label.Margin;
            BarLabel.FontSize = DataTable.TextSize;
            BarTrack.Height = BarHeight;
            OverflowTrack.Height = BarHeight;
            ActualThemeChanged += (_, _) => DrawBar();
            Label.IsTextTrimmedChanged += (_, _) => UpdateToolTip();
        }

        private const double BarHeight = 20; // the height of the track of a bar cell (first cut)
        private const double OverflowGap = 4; // between a bar and the bar of what goes past the whole (first cut; 2 or 4)
        private static readonly TextBlock BarMeasurer = new() { FontSize = DataTable.TextSize }; // measures the widest text of a column of bar cells

        // shows a cell of the model, or none:
        // the side its text stands on and its kind, then what it holds
        // (the same cell again only takes the side and the kind)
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

        private void Cell_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Update(); // the cell of the model changed

        // --- subtle fill: hover, press and mark ---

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

        // marks the cell as the current cell of its table, or takes the mark off it
        public void SetMarked(bool marked)
        {
            if (_marked == marked) return;
            _marked = marked;
            UpdatePointer();
        }

        // hides the content of the cell while an editor lies over it, or shows it again
        // (the editor is see-through in the dark theme, so the text of the cell would show beside the text typed)
        public void SetEdited(bool edited) => Label.Opacity = EmptyLabel.Opacity = LeadGlyph.Opacity = edited ? 0 : 1;

        // picks the pointer state: pressed first, then the current cell, at rest or under the pointer, then hover
        private void UpdatePointer()
        {
            string state = _pressed ? "Pressed" : _marked ? (_pointerOver ? "MarkedPointerOver" : "Marked") : _pointerOver ? "PointerOver" : "Normal";
            VisualStateManager.GoToState(this, state, false);
        }

        // --- what the cell holds ---

        // shows the cell of the model:
        // its text with the lead glyph or the dash, or its bar or its seat squares, then its cell box and its tooltip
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

        // the tooltip of the cell:
        // - a bar cell: its parts, one per line
        // - any other cell: its whole text while it is cut short, then what is wrong with the cell
        private void UpdateToolTip()
        {
            string? full = Label.IsTextTrimmed && Label.Text.Length > 0 ? Label.Text : null;
            string? tip = _cell is BarCell bar ? PartsText(bar) : full != null && _cell?.Problem != null ? $"{full}\n{_cell.Problem}" : full ?? _cell?.Problem;
            ToolTipService.SetToolTip(this, tip);
        }

        // --- bar cell ---

        private void BarTrack_SizeChanged(object sender, SizeChangedEventArgs e) => DrawBar();

        private void BarArea_SizeChanged(object sender, SizeChangedEventArgs e) => SizeBar();

        // sets the lengths of a bar cell:
        // - the text gets the room of the widest text of the column
        // - the bars get their share of what is left: the whole first, then after OverflowGap what goes past it,
        //   each as long as its count
        // - a bar shorter than 2 does not show
        // 200 left, a share of 1, 6 in the whole and 2 past it → 147 and 49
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

        // draws the parts of the whole into the track, inside its border of 1 on each side
        private void DrawBar()
        {
            double inner = Math.Max(0, BarTrack.ActualWidth - 2);
            if (_cell is BarCell bar) ChoiceBarParts.Fill(BarParts, bar.Parts, inner, ActualTheme == ElementTheme.Dark);
            else BarParts.Children.Clear();
            DrawOverflow();
        }

        // draws the parts past the whole into the dashed bar, inside its frame of 1 on each side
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
