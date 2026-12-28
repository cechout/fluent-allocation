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
    // the import dialog:
    // a workbook or two csv files, the number of attribute columns, and a preview of what that reads; the counts
    // of rows and priorities are found in the data
    public partial class ImportViewModel : ObservableObject, IDisposable
    {
        // === fields ===

        private const string ChoosePrompt = "Click to choose";
        private const int PreviewRows = 3;

        private readonly IFileDialogService _fileDialogs;
        private XLWorkbook? _workbook;


        // === constructor ===

        public ImportViewModel(IFileDialogService fileDialogs)
        {
            _fileDialogs = fileDialogs;
        }


        // === source ===

        // the index of the segment: a workbook, or two csv files
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsWorkbook), nameof(IsCsv))]
        public partial int SourceIndex { get; set; }

        public bool IsWorkbook => SourceIndex == 0;
        public bool IsCsv => SourceIndex == 1;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(WorkbookLabel))]
        public partial string? WorkbookPath { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ParticipantsCsvLabel))]
        public partial string? ParticipantsCsvPath { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(OptionsCsvLabel))]
        public partial string? OptionsCsvPath { get; set; }

        public string WorkbookLabel => Label(WorkbookPath);
        public string ParticipantsCsvLabel => Label(ParticipantsCsvPath);
        public string OptionsCsvLabel => Label(OptionsCsvPath);

        // a double, since that is what a NumberBox binds
        [ObservableProperty]
        public partial double AttributeCount { get; set; }

        partial void OnSourceIndexChanged(int value) => Load();
        partial void OnAttributeCountChanged(double value)
        {
            double whole = double.IsNaN(value) || value < 0 ? 0 : Math.Round(value);
            if (whole != value) AttributeCount = whole;
            else Refresh();
        }


        // === what it reads ===

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasProblem))]
        public partial string Problem { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string Summary { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string PreviewHeaders { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string PreviewCells { get; set; } = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasPreview))]
        public partial bool CanImport { get; set; }

        public bool HasProblem => Problem.Length > 0;
        public bool HasPreview => CanImport;

        // set while CanImport is true
        public AllocationInput? Input { get; private set; }
        public SourceLayout? Layout { get; private set; }

        // the name of the source, offered for the project file
        public string SuggestedName => Path.GetFileNameWithoutExtension(IsWorkbook ? WorkbookPath : ParticipantsCsvPath) ?? "Allocation";


        // === commands ===

        [RelayCommand]
        private async Task PickWorkbookAsync()
        {
            string? path = await _fileDialogs.PickToOpenAsync(FileKind.Workbook);
            if (path == null) return;

            WorkbookPath = path;
            Load(guessAttributes: true);
        }

        [RelayCommand]
        private async Task PickParticipantsCsvAsync()
        {
            string? path = await _fileDialogs.PickToOpenAsync(FileKind.Csv);
            if (path == null) return;

            ParticipantsCsvPath = path;
            Load(guessAttributes: true);
        }

        [RelayCommand]
        private async Task PickOptionsCsvAsync()
        {
            string? path = await _fileDialogs.PickToOpenAsync(FileKind.Csv);
            if (path == null) return;

            OptionsCsvPath = path;
            Load();
        }


        // === dropped files ===

        public static bool IsWorkbookFile(string path) => Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase);

        public static bool IsCsvFile(string path) => Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase);

        // files dropped onto the window: a workbook, or one or two csv files, where the one named for options holds
        // the options and otherwise the second does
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

        // opens the chosen source anew; the attribute count is guessed from the headers once per new participants file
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

        private void Show(string problem)
        {
            Input = null;
            Layout = null;
            Problem = problem;
            Summary = string.Empty;
            CanImport = false;
        }

        // the first rows of sheet 1 in the format of SheetPreview: the attribute headers marked optional, so they
        // stand apart from the priorities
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
                rows.Add(string.Join("|", Enumerable.Range(1, columns).Select(column => Clean(sheet.Cell(row, column).GetFormattedString()))));
            }

            PreviewHeaders = string.Join(", ", headers);
            PreviewCells = string.Join("; ", rows);
        }

        // the separators of SheetPreview cannot appear inside a cell
        private static string Clean(string text) => text.Replace(",", " ").Replace(";", " ").Replace("|", " ").Replace("?", " ").Trim();

        private static string Count(int count, string one, string? many = null) => count == 1 ? $"1 {one}" : $"{count} {many ?? one + "s"}";

        private static string Label(string? path) => path == null ? ChoosePrompt : Path.GetFileName(path);

        public void Dispose()
        {
            _workbook?.Dispose();
            _workbook = null;
        }
    }
}
