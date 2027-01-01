using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using FluentAllocation.Models;

namespace FluentAllocation.Engines
{
    // the result as a workbook, its sheets in this order:
    // - Participants: everyone in source order, with their attributes and their options
    // - Options: a block per option in source order, with whoever got it
    // - Groups: a block per value of the group attribute (only when grouping)
    // - Unallocated: whoever still lacks options (only when someone does)
    // - Lottery record: every step of the run (only when the result has a record)
    //
    // the chosen file holds exactly these sheets afterwards, whether it was new or existing
    //
    // optionsPerParticipant is the number of option columns;
    // groupAttribute is null for no Groups sheet
    public static class ResultWorkbookWriter
    {
        // === fields ===

        // sheet names
        public const string ParticipantsSheet = "Participants";
        public const string OptionsSheet = "Options";
        public const string GroupsSheet = "Groups";
        public const string UnallocatedSheet = "Unallocated";
        public const string RecordSheet = "Lottery record";

        // attribute names and values sort the same way everywhere, ignoring case as the grouping does
        private static readonly StringComparer SortOrder = StringComparer.InvariantCultureIgnoreCase;


        // === public api ===

        public static void Write(string path, AllocationInput input, AllocationResult result, int optionsPerParticipant, string? groupAttribute)
        {
            using XLWorkbook workbook = Build(input, result, optionsPerParticipant, groupAttribute);

            // saved to a stream of our own, so a file that is open elsewhere fails here with a message rather than
            // halfway through
            try
            {
                using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                workbook.SaveAs(stream);
            }
            catch (IOException exception)
            {
                throw new AllocationException("The result workbook is open in another program. Close it there and export again.", exception);
            }
            catch (UnauthorizedAccessException exception)
            {
                throw new AllocationException("The result workbook cannot be written here. Choose a folder you can save to.", exception);
            }
        }

        // the workbook with every sheet of the result; the caller disposes it
        public static XLWorkbook Build(AllocationInput input, AllocationResult result, int optionsPerParticipant, string? groupAttribute)
        {
            var workbook = new XLWorkbook();
            List<string> attributeNames = input.AttributeNames.OrderBy(name => name, SortOrder).ToList();
            int optionColumns = optionsPerParticipant;

            // participants
            IXLWorksheet participants = workbook.AddWorksheet(ParticipantsSheet);
            int row = WriteHeader(participants, 1, attributeNames, optionColumns);
            WriteParticipants(participants, row, input.Participants, attributeNames, result, withOptions: true);

            // options, one block per option in source order: its name, the header, whoever got it, an empty row
            IXLWorksheet options = workbook.AddWorksheet(OptionsSheet);
            row = 1;
            foreach (Option option in input.Options)
            {
                Set(options.Cell(row, 1), option.Name.Value);
                row = WriteHeader(options, row + 1, attributeNames, 0);

                IEnumerable<Participant> members = input.Participants.Where(participant => result.Assignments[participant].Contains(option));
                row = WriteParticipants(options, row, members, attributeNames, result, withOptions: false) + 1;
            }

            // groups, one block per value of the chosen attribute:
            // the attribute and the value ("Class 10a"), the header, whoever has the value, an empty row
            if (groupAttribute != null)
            {
                IXLWorksheet groups = workbook.AddWorksheet(GroupsSheet);
                string key = ResolveAttribute(input, groupAttribute);
                row = 1;

                foreach (string value in GroupValues(input, key))
                {
                    groups.Cell(row, 1).Value = $"{key} {value}";
                    row = WriteHeader(groups, row + 1, attributeNames, optionColumns);

                    IEnumerable<Participant> members = input.Participants.Where(participant => SortOrder.Equals(participant.Attributes[key].Text, value));
                    row = WriteParticipants(groups, row, members, attributeNames, result, withOptions: true) + 1;
                }
            }

            // unallocated
            if (result.Unallocated.Count > 0)
            {
                IXLWorksheet unallocated = workbook.AddWorksheet(UnallocatedSheet);
                row = WriteHeader(unallocated, 1, attributeNames, optionColumns);
                WriteParticipants(unallocated, row, result.Unallocated, attributeNames, result, withOptions: true);
            }

            // the record of every draw, when the result comes from a run that kept one
            if (result.Record.Count > 0)
            {
                IXLWorksheet record = workbook.AddWorksheet(RecordSheet);
                for (int column = 0; column < AllocationExplanation.RecordHeader.Count; column++) record.Cell(1, column + 1).Value = AllocationExplanation.RecordHeader[column];
                row = 2;
                foreach (object?[] fields in AllocationExplanation.RecordRows(result))
                {
                    for (int column = 0; column < fields.Length; column++)
                    {
                        IXLCell cell = record.Cell(row, column + 1);
                        if (fields[column] is int number) cell.Value = number;
                        else if (fields[column] is string text) cell.Value = text;
                    }
                    row++;
                }
            }

            return workbook;
        }

        // the attribute as the project spells it, for a name typed in any case; a name no attribute has is an error:
        // class → "Class"
        public static string ResolveAttribute(AllocationInput input, string typedName)
        {
            string? match = input.AttributeNames.FirstOrDefault(name => string.Equals(name, typedName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;

            string known = input.AttributeNames.Count == 0
                ? "The project has no attributes."
                : $"The attributes are: {string.Join(", ", input.AttributeNames)}.";
            throw new AllocationException($"There is no attribute named \"{typedName.Trim()}\". {known}");
        }


        // === private helpers ===

        // every distinct value alphabetically, each spelled as it first appears:
        // 10b, 10A, 10a → 10A, 10b
        private static IEnumerable<string> GroupValues(AllocationInput input, string key)
        {
            return input.Participants
                .Select(participant => participant.Attributes[key].Text)
                .Distinct(SortOrder)
                .OrderBy(value => value, SortOrder);
        }

        // writes the header: Id, Name, the attributes, then Option 1 to Option n; returns the row below it:
        // Id | Name | Age | Class | Option 1
        private static int WriteHeader(IXLWorksheet sheet, int row, List<string> attributeNames, int optionColumns)
        {
            int column = 1;
            sheet.Cell(row, column++).Value = "Id";
            sheet.Cell(row, column++).Value = "Name";
            foreach (string name in attributeNames) sheet.Cell(row, column++).Value = name;
            for (int number = 1; number <= optionColumns; number++) sheet.Cell(row, column++).Value = $"Option {number}";

            return row + 1;
        }

        // writes one row per participant; returns the row below the last one
        private static int WriteParticipants(IXLWorksheet sheet, int row, IEnumerable<Participant> participants, List<string> attributeNames, AllocationResult result, bool withOptions)
        {
            foreach (Participant participant in participants)
            {
                int column = 1;
                sheet.Cell(row, column++).Value = participant.Id;
                Set(sheet.Cell(row, column++), participant.Name.Value);
                foreach (string name in attributeNames) Set(sheet.Cell(row, column++), participant.Attributes[name].Value);

                if (withOptions)
                {
                    foreach (Option option in result.Assignments[participant]) Set(sheet.Cell(row, column++), option.Name.Value);
                }

                row++;
            }

            return row;
        }

        // the value as it was read; an empty source cell stays empty
        private static void Set(IXLCell cell, XLCellValue value)
        {
            if (!value.IsBlank) cell.Value = value;
        }
    }
}
