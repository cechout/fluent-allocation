using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using FluentAllocation.Services;

namespace FluentAllocation.ViewModels
{
    // the view model of the import dialog:
    // - source: a workbook or two csv files, and the number of attribute columns
    // - what it reads: a problem, or the summary and the sheet preview
    //
    // the counts of rows and priorities are found in the data
    public partial class ImportViewModel : ObservableObject, IDisposable
    {
        // === fields ===

        private const string ChoosePrompt = "Click to choose"; // the text of a file row without a file
        private const int PreviewRows = 3; // the rows of values the sheet preview shows at most

        private readonly IFileDialogService _fileDialogs;
        private XLWorkbook? _workbook; // the source as opened, two csv files as one workbook too; null while none is open


        // === constructor ===

        public ImportViewModel(IFileDialogService fileDialogs)
        {
            _fileDialogs = fileDialogs;
        }


        // === source ===

        // source picker:
        // 0 = a workbook, 1 = two csv files
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsWorkbook), nameof(IsCsv))]
        public partial int SourceIndex { get; set; }

        public bool IsWorkbook => SourceIndex == 0;
        public bool IsCsv => SourceIndex == 1;

        // source picker: the other source was picked, so that source is opened and read
        partial void OnSourceIndexChanged(int value) => Load();

        // --- file rows ---
        // the path of the file of each file row; null while none is picked
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(WorkbookLabel))]
        public partial string? WorkbookPath { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ParticipantsCsvLabel))]
        public partial string? ParticipantsCsvPath { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(OptionsCsvLabel))]
        public partial string? OptionsCsvPath { get; set; }

        // the text of each file row
        // (see Label)
        public string WorkbookLabel => Label(WorkbookPath);
        public string ParticipantsCsvLabel => Label(ParticipantsCsvPath);
        public string OptionsCsvLabel => Label(OptionsCsvPath);

        // file row of the workbook:
        // a click picks a workbook, which is opened and read with the attribute columns guessed from its headers
        [RelayCommand]
        private async Task PickWorkbookAsync()
        {
            string? path = await _fileDialogs.PickToOpenAsync(FileKind.Workbook);
            if (path == null) return;

            WorkbookPath = path;
            Load(guessAttributes: true);
        }

        // file row of the participants:
        // a click picks a csv file; the source is opened and read with the attribute columns guessed from its headers
        [RelayCommand]
        private async Task PickParticipantsCsvAsync()
        {
            string? path = await _fileDialogs.PickToOpenAsync(FileKind.Csv);
            if (path == null) return;

            ParticipantsCsvPath = path;
            Load(guessAttributes: true);
        }

        // file row of the options:
        // a click picks a csv file; the source is opened and read with the attribute columns as they are
        [RelayCommand]
        private async Task PickOptionsCsvAsync()
        {
            string? path = await _fileDialogs.PickToOpenAsync(FileKind.Csv);
            if (path == null) return;

            OptionsCsvPath = path;
            Load();
        }

        // --- attribute columns box ---
        // its value; a double, since that is what a NumberBox binds
        [ObservableProperty]
        public partial double AttributeCount { get; set; }

        // its value changed:
        // a value that is no whole number from 0 on is set right first, then the source is read again:
        // 2.4 → 2
        // -1  → 0
        // NaN → 0
        partial void OnAttributeCountChanged(double value)
        {
            double whole = double.IsNaN(value) || value < 0 ? 0 : Math.Round(value);
            if (whole != value) AttributeCount = whole;
            else Refresh();
        }


        // === what it reads ===

        // problem bar: why the source does not read; empty while it reads or none is open
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasProblem))]
        public partial string Problem { get; set; } = string.Empty;

        // summary: what the source reads as, e.g. "24 participants, 8 options, 1 attribute and 3 priorities"
        [ObservableProperty]
        public partial string Summary { get; set; } = string.Empty;

        // --- sheet preview ---
        // the header and the first rows of the source, in the format of SheetPreview
        // (see BuildPreview)
        [ObservableProperty]
        public partial string PreviewHeaders { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string PreviewCells { get; set; } = string.Empty;

        // the source reads, so the dialog can be confirmed
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPreview))]
        public partial bool CanImport { get; set; }

        public bool HasProblem => Problem.Length > 0;
        public bool HasPreview => CanImport;

        // --- result ---
        // what the source read as and where its columns lie; set while CanImport is true
        public AllocationInput? Input { get; private set; }
        public SourceLayout? Layout { get; private set; }

        // the name of the source, offered for the project file; "Allocation" while no file is picked:
        // "C:\Data\Staff.xlsx" → "Staff"
        // (of two csv files, the name of the participants file)
        public string SuggestedName => Path.GetFileNameWithoutExtension(IsWorkbook ? WorkbookPath : ParticipantsCsvPath) ?? "Allocation";


        // === dropped files ===

        public static bool IsWorkbookFile(string path) => Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase);

        public static bool IsCsvFile(string path) => Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase);

        // fills the dialog with files dropped onto the window:
        // - a workbook among them: the workbook
        // - else one or two csv files: the one named for options holds the options, otherwise the second one does
        // "staff.csv", "options.csv" → participants "staff.csv", options "options.csv"
        // "options.csv", "staff.csv" → participants "staff.csv", options "options.csv"
        // "a.csv", "b.csv"           → participants "a.csv", options "b.csv"
        public void Fill(IReadOnlyList<string> paths)
        {
            string? workbook = paths.FirstOrDefault(IsWorkbookFile);
            if (workbook != null)
            {
                WorkbookPath = workbook;
                SourceIndex = 0;
            }
            else
            {
                List<string> csv = paths.Where(IsCsvFile).Take(2).ToList();
                if (csv.Count == 0) return;
                string? options = csv.FirstOrDefault(path => Path.GetFileName(path).Contains("option", StringComparison.OrdinalIgnoreCase))
                    ?? (csv.Count == 2 ? csv[1] : null);
                ParticipantsCsvPath = csv.FirstOrDefault(path => path != options);
                OptionsCsvPath = options;
                SourceIndex = 1;
            }

            Load(guessAttributes: true);
        }


        // === reading ===

        // opens the chosen source anew and reads it
        // guessAttributes: the attribute count is guessed from the headers, once per new workbook or participants file
        private void Load(bool guessAttributes = false)
        {
            _workbook?.Dispose();
            _workbook = null;

            try
            {
                if (IsWorkbook && WorkbookPath != null) _workbook = SourceWorkbookReader.Open(WorkbookPath);
                else if (IsCsv && ParticipantsCsvPath != null && OptionsCsvPath != null) _workbook = CsvSource.Open(ParticipantsCsvPath, OptionsCsvPath);

                if (_workbook != null && guessAttributes)
                {
                    int guess = SourceWorkbookReader.GuessAttributeCount(_workbook);
                    if (guess != AttributeCount)
                    {
                        AttributeCount = guess; // refreshes
                        return;
                    }
                }
            }
            catch (AllocationException exception)
            {
                Show(exception.Message);
                return;
            }

            Refresh();
        }

        // reads the open source with the attribute count as set:
        // - it reads: the summary and the sheet preview show, and the dialog can be confirmed
        // - it does not: the problem bar says why
        // - none is open: nothing shows
        private void Refresh()
        {
            if (_workbook == null)
            {
                Show(string.Empty);
                return;
            }

            try
            {
                SourceLayout layout = SourceWorkbookReader.Detect(_workbook, (int)AttributeCount);
                AllocationInput input = SourceWorkbookReader.Read(_workbook, layout);

                Input = input;
                Layout = layout;
                Summary = $"{Count(layout.ParticipantCount, "participant")}, {Count(layout.OptionCount, "option")}, " +
                    $"{Count(layout.AttributeCount, "attribute")} and {Count(layout.PriorityCount, "priority", "priorities")}";
                BuildPreview(_workbook.Worksheet(1), layout);
                Problem = string.Empty;
                CanImport = true;
            }
            catch (AllocationException exception)
            {
                Show(exception.Message);
            }
        }

        // shows a problem in place of the summary and the sheet preview; an empty problem shows nothing
        private void Show(string problem)
        {
            Input = null;
            Layout = null;
            Problem = problem;
            Summary = string.Empty;
            CanImport = false;
        }

        // builds the sheet preview: the header and the first rows of the first worksheet, in the format of SheetPreview;
        // the attribute headers are marked optional, so they stand apart from the priorities:
        // one attribute, two priorities → "Id, Name, Department?, Priority 1, Priority 2"
        // two rows of values            → "1|Avery|Sales|Week 30|Week 31; 2|Robin|Sales|Week 31|Week 30"
        private void BuildPreview(IXLWorksheet sheet, SourceLayout layout)
        {
            int columns = 2 + layout.AttributeCount + layout.PriorityCount;
            var headers = new List<string>();
            for (int column = 1; column <= columns; column++)
            {
                string header = Clean(sheet.Cell(1, column).GetFormattedString());
                bool isAttribute = column > 2 && column <= 2 + layout.AttributeCount;
                headers.Add(isAttribute ? header + "?" : header);
            }

            var rows = new List<string>();
            for (int row = 2; row < 2 + Math.Min(PreviewRows, layout.ParticipantCount); row++)
            {
                rows.Add(string.Join("|", Enumerable.Range(1, columns).Select(column => Clean(sheet.Cell(row, column).GetFormattedString(), isHeader: false))));
            }

            PreviewHeaders = string.Join(", ", headers);
            PreviewCells = string.Join("; ", rows);
        }

        // takes the separators of SheetPreview out of a cell text, since they cannot appear inside a cell:
        // "Sales, North" → "Sales  North"
        // (a header also loses its question marks, since one at its end marks an attribute column)
        private static string Clean(string text, bool isHeader = true)
        {
            string cleaned = text.Replace(",", " ").Replace(";", " ").Replace("|", " ");
            return (isHeader ? cleaned.Replace("?", " ") : cleaned).Trim();
        }

        // a count with its noun:
        // 1, "option"                   → "1 option"
        // 24, "option"                  → "24 options"
        // 3, "priority", "priorities"   → "3 priorities"
        private static string Count(int count, string one, string? many = null) => count == 1 ? $"1 {one}" : $"{count} {many ?? one + "s"}";

        // the text of a file row: the name of its file, or ChoosePrompt while none is picked:
        // "C:\Data\Staff.xlsx" → "Staff.xlsx"
        private static string Label(string? path) => path == null ? ChoosePrompt : Path.GetFileName(path);

        public void Dispose()
        {
            _workbook?.Dispose();
            _workbook = null;
        }
    }
}
