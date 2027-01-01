using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ClosedXML.Excel;
using FluentAllocation.Models;

namespace FluentAllocation.Engines
{
    // the reader of the source workbook:
    // - sheet 1: the participants
    // - sheet 2: the options
    //
    // names and header labels do not matter, only the order of the sheets and of the columns;
    // a SourceLayout decides how far it reads
    //
    // every problem a user can fix ends in an AllocationException that names the sheet and the cell:
    // Sheet 1 "People", C2: "Art" is not an option Id.
    public static class SourceWorkbookReader
    {
        // === public api ===

        // opens the workbook at path, shared for reading, so a workbook that is open in Excel can still be read;
        // the caller disposes it
        public static XLWorkbook Open(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                return new XLWorkbook(stream);
            }
            catch (AllocationException)
            {
                throw;
            }
            catch (FileNotFoundException exception)
            {
                throw new AllocationException("The source workbook no longer exists. Choose it again.", exception);
            }
            catch (IOException exception)
            {
                throw new AllocationException($"The source workbook could not be opened: {exception.Message}", exception);
            }
            catch (Exception exception)
            {
                throw new AllocationException("The source workbook could not be read. It has to be an Excel workbook (.xlsx).", exception);
            }
        }

        // reads the options first, so every priority can be held against their Ids
        public static AllocationInput Read(XLWorkbook workbook, SourceLayout layout)
        {
            RequireTwoSheets(workbook);

            List<Option> options = ReadOptions(workbook.Worksheet(2), layout.OptionCount);
            var optionIds = new HashSet<int>();
            foreach (Option option in options) optionIds.Add(option.Id);

            IXLWorksheet participantSheet = workbook.Worksheet(1);
            List<string> attributeNames = ReadAttributeNames(participantSheet, layout.AttributeCount);
            List<Participant> participants = ReadParticipants(participantSheet, layout, attributeNames, optionIds);

            return new AllocationInput(participants, options, attributeNames);
        }

        // the layout the data shows:
        // the rows down to the first empty Id on each sheet, and every column of sheet 1 after the attributes as a
        // priority:
        // 6 columns used, 1 attribute → 6 - 2 (Id and name) - 1 = 3 priorities
        public static SourceLayout Detect(XLWorkbook workbook, int attributeCount)
        {
            RequireTwoSheets(workbook);
            IXLWorksheet participantSheet = workbook.Worksheet(1);
            int lastColumn = participantSheet.LastColumnUsed()?.ColumnNumber() ?? 0;

            return new SourceLayout
            {
                ParticipantCount = FilledRows(participantSheet),
                OptionCount = FilledRows(workbook.Worksheet(2)),
                AttributeCount = attributeCount,
                PriorityCount = Math.Max(0, lastColumn - 2 - attributeCount)
            };
        }

        // the columns from C up to the first header that names a priority, one that holds "priorit" or "wish";
        // a first guess the import dialog offers, which the user corrects where the headers say nothing:
        // Id | Name | Team | Priority 1 | Priority 2 → 1
        // Id | Name | Team | A | B                   → 0
        public static int GuessAttributeCount(XLWorkbook workbook)
        {
            RequireTwoSheets(workbook);
            IXLWorksheet sheet = workbook.Worksheet(1);
            int lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;

            for (int column = 3; column <= lastColumn; column++)
            {
                string header = sheet.Cell(1, column).GetFormattedString();
                if (header.Contains("priorit", StringComparison.OrdinalIgnoreCase) || header.Contains("wish", StringComparison.OrdinalIgnoreCase)) return column - 3;
            }

            return 0;
        }

        private static void RequireTwoSheets(XLWorkbook workbook)
        {
            if (workbook.Worksheets.Count < 2)
            {
                throw new AllocationException("The source workbook needs two sheets: the participants first, the options second.");
            }
        }

        // the rows from row 2 down to the first empty Id
        private static int FilledRows(IXLWorksheet sheet)
        {
            int row = 2;
            while (!IsEmpty(sheet.Cell(row, 1).Value)) row++;
            return row - 2;
        }


        // === options ===

        // A id, B name, C capacity, from row 2
        private static List<Option> ReadOptions(IXLWorksheet sheet, int count)
        {
            var options = new List<Option>();
            var seen = new HashSet<int>();

            for (int row = 2; row <= count + 1; row++)
            {
                int id = ReadId(sheet, row, "Options", count, seen);

                IXLCell capacityCell = sheet.Cell(row, 3);
                if (!TryWholeNumber(capacityCell.Value, out int capacity) || capacity < 0)
                {
                    throw new AllocationException($"{Where(sheet, capacityCell)}: the capacity has to be a whole number of 0 or more.");
                }

                options.Add(new Option(id, ToSheetValue(sheet.Cell(row, 2)), capacity));
            }

            return options;
        }


        // === participants ===

        // the row 1 labels of the attribute columns, C onwards
        private static List<string> ReadAttributeNames(IXLWorksheet sheet, int count)
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int column = 3; column < 3 + count; column++)
            {
                IXLCell headerCell = sheet.Cell(1, column);
                string name = headerCell.GetFormattedString().Trim();

                // grouping and the result columns go by name, so two equal names could not be told apart
                if (!seen.Add(name))
                {
                    throw new AllocationException($"{Where(sheet, headerCell)}: two attribute columns are both named \"{name}\".");
                }

                names.Add(name);
            }

            return names;
        }

        // A id, B name, then the attribute columns, then the priority columns, from row 2
        private static List<Participant> ReadParticipants(IXLWorksheet sheet, SourceLayout layout, List<string> attributeNames, HashSet<int> optionIds)
        {
            var participants = new List<Participant>();
            var seen = new HashSet<int>();
            int firstPriorityColumn = 3 + attributeNames.Count;

            for (int row = 2; row <= layout.ParticipantCount + 1; row++)
            {
                int id = ReadId(sheet, row, "Participants", layout.ParticipantCount, seen);

                var attributes = new Dictionary<string, SheetValue>(StringComparer.OrdinalIgnoreCase);
                for (int index = 0; index < attributeNames.Count; index++)
                {
                    attributes[attributeNames[index]] = ToSheetValue(sheet.Cell(row, 3 + index));
                }

                List<int> priorities = ReadPriorities(sheet, row, firstPriorityColumn, layout.PriorityCount, optionIds);

                participants.Add(new Participant(id, ToSheetValue(sheet.Cell(row, 2)), attributes, priorities));
            }

            return participants;
        }

        // walks the priority columns left to right;
        // an empty cell, an id that is no option and an id this participant already chose are skipped, so the later
        // priorities move up a rank; with the options 1, 2 and 3:
        // empty, 3, empty, 1 → 3, 1
        // 9, 0, -1, 2        → 2
        // 2, 2, 3, 2, 1      → 2, 3, 1
        private static List<int> ReadPriorities(IXLWorksheet sheet, int row, int firstColumn, int count, HashSet<int> optionIds)
        {
            var priorities = new List<int>();

            for (int column = firstColumn; column < firstColumn + count; column++)
            {
                IXLCell cell = sheet.Cell(row, column);
                if (IsEmpty(cell.Value)) continue;

                if (!TryWholeNumber(cell.Value, out int optionId))
                {
                    throw new AllocationException($"{Where(sheet, cell)}: \"{cell.GetFormattedString()}\" is not an option Id.");
                }

                if (optionIds.Contains(optionId) && !priorities.Contains(optionId)) priorities.Add(optionId);
            }

            return priorities;
        }


        // === cells ===

        // column A of a counted row; empty means the count is larger than the data
        private static int ReadId(IXLWorksheet sheet, int row, string countName, int count, HashSet<int> seen)
        {
            IXLCell cell = sheet.Cell(row, 1);

            if (IsEmpty(cell.Value))
            {
                throw new AllocationException($"{Where(sheet, cell)}: the Id is empty, but {countName} is set to {count}. Lower it to the number of rows in the sheet.");
            }

            if (!TryWholeNumber(cell.Value, out int id))
            {
                throw new AllocationException($"{Where(sheet, cell)}: the Id \"{cell.GetFormattedString()}\" is not a whole number.");
            }

            if (!seen.Add(id))
            {
                throw new AllocationException($"{Where(sheet, cell)}: the Id {id} appears twice.");
            }

            return id;
        }

        private static SheetValue ToSheetValue(IXLCell cell)
        {
            return IsEmpty(cell.Value) ? SheetValue.Empty : new SheetValue(cell.GetFormattedString(), cell.Value);
        }

        // blank, or text of nothing but white space
        private static bool IsEmpty(XLCellValue value)
        {
            return value.IsBlank || (value.IsText && string.IsNullOrWhiteSpace(value.GetText()));
        }

        // a number without a fraction, or text that reads as one:
        // 5     → 5
        // " 2 " → 2
        // 1.5   → false
        private static bool TryWholeNumber(XLCellValue value, out int number)
        {
            number = 0;

            if (value.IsNumber)
            {
                double raw = value.GetNumber();
                if (raw != Math.Floor(raw) || raw < int.MinValue || raw > int.MaxValue) return false;

                number = (int)raw;
                return true;
            }

            return value.IsText && int.TryParse(value.GetText().Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
        }

        // where a cell is, as a message opens:
        // Sheet 1 "People", C2
        private static string Where(IXLWorksheet sheet, IXLCell cell)
        {
            return $"Sheet {sheet.Position} \"{sheet.Name}\", {cell.Address.ToStringRelative()}";
        }
    }
}
