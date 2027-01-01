using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // the kind of a cell of the sheet preview, which picks its template:
    // - Frame: a column letter, a row number or the corner between them
    // - Required: a header the workbook must have
    // - Optional: a header the workbook may leave out
    public enum SheetCellKind
    {
        Frame,
        Required,
        Optional,
        Text,
        Number
    }

    // one cell of the sheet preview
    public sealed record SheetCell(string Text, SheetCellKind Kind);

    // the sheet preview:
    // a few rows of a worksheet as Excel draws them, for the import dialog:
    // column letters, row numbers, a header row and some values
    //
    // its two texts:
    // - Headers: a comma separated list; a header ending in ? is optional
    // - Rows: separates rows with ; and cells with |
    // "Id, Name, Department?" with "1|Avery|Sales; 2|Robin|Sales" → a header row, two rows of values, one empty row
    //
    // one empty row always follows, the way a worksheet runs on below its data
    public sealed partial class SheetPreview : UserControl
    {
        // === dependency properties ===

        // DependencyProperty: Headers
        // the headers of the worksheet
        public static readonly DependencyProperty HeadersProperty = DependencyProperty.Register(
            nameof(Headers), typeof(string), typeof(SheetPreview), new PropertyMetadata(string.Empty, OnContentChanged));

        // DependencyProperty: Rows
        // the rows of values under the headers
        public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
            nameof(Rows), typeof(string), typeof(SheetPreview), new PropertyMetadata(string.Empty, OnContentChanged));

        public string Headers
        {
            get => (string)GetValue(HeadersProperty);
            set => SetValue(HeadersProperty, value);
        }

        public string Rows
        {
            get => (string)GetValue(RowsProperty);
            set => SetValue(RowsProperty, value);
        }


        // === constructor ===

        public SheetPreview()
        {
            this.InitializeComponent();
        }


        // === building ===

        // Headers or Rows changed: the worksheet is built again
        private static void OnContentChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            ((SheetPreview)sender).Rebuild();
        }

        // builds the cells of the worksheet from Headers and Rows
        private void Rebuild()
        {
            CellGrid.Children.Clear();

            string[] headers = Headers.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            string[] rows = Rows.Split(';', StringSplitOptions.RemoveEmptyEntries);

            // the frame: the corner, a letter per column, a number per row
            Place(0, 0, string.Empty, SheetCellKind.Frame);
            for (int column = 1; column <= headers.Length; column++) Place(0, column, ColumnLetters(column), SheetCellKind.Frame);
            for (int row = 1; row < rows.Length + 3; row++) Place(row, 0, row.ToString(), SheetCellKind.Frame);

            // row 1, the header
            for (int column = 1; column <= headers.Length; column++)
            {
                string header = headers[column - 1];
                bool optional = header.EndsWith('?');
                Place(1, column, optional ? header.TrimEnd('?') : header, optional ? SheetCellKind.Optional : SheetCellKind.Required);
            }

            // the values, and an empty row below them
            for (int row = 0; row <= rows.Length; row++)
            {
                string[] cells = row < rows.Length ? rows[row].Split('|') : Array.Empty<string>();
                for (int column = 1; column <= headers.Length; column++)
                {
                    string text = column - 1 < cells.Length ? cells[column - 1].Trim() : string.Empty;
                    Place(row + 2, column, text, int.TryParse(text, out _) ? SheetCellKind.Number : SheetCellKind.Text);
                }
            }
        }

        // the letters of a column, as a spreadsheet names it:
        // 1  → "A"
        // 26 → "Z"
        // 27 → "AA"
        private static string ColumnLetters(int column)
        {
            string letters = string.Empty;
            for (; column > 0; column = (column - 1) / 26) letters = (char)('A' + (column - 1) % 26) + letters;
            return letters;
        }

        // places one cell at row and column; its template is the resource called after its kind:
        // Frame → "FrameCell"
        private void Place(int row, int column, string text, SheetCellKind kind)
        {
            var cell = new ContentPresenter
            {
                Content = new SheetCell(text, kind),
                ContentTemplate = (DataTemplate)Resources[kind + "Cell"],
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };

            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            CellGrid.Children.Add(cell);
        }
    }
}
