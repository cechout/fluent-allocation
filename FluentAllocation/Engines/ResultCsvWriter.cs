using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FluentAllocation.Models;

namespace FluentAllocation.Engines
{
    // the result as one csv file:
    // every participant with their attributes and the options they got, as the Participants sheet of the result
    // workbook does
    //
    // separated by the list separator of the region and saved as utf-8 with a byte order mark, so Excel opens it
    // into columns and keeps every letter
    public static class ResultCsvWriter
    {
        // === public api ===

        // writes the result to path;
        // the record of every draw goes into a second file beside it, when there is one:
        // result.csv → result lottery record.csv
        public static void Write(string path, AllocationInput input, AllocationResult result, int optionsPerParticipant)
        {
            string separator = CultureInfo.CurrentCulture.TextInfo.ListSeparator;
            string text = Build(input, result, optionsPerParticipant, separator);

            try
            {
                File.WriteAllText(path, text, new UTF8Encoding(true));
                if (result.Record.Count > 0) File.WriteAllText(RecordPath(path), BuildRecord(result, separator), new UTF8Encoding(true));
            }
            catch (IOException exception)
            {
                throw new AllocationException("The csv file is open in another program. Close it there and export again.", exception);
            }
            catch (UnauthorizedAccessException exception)
            {
                throw new AllocationException("The csv file cannot be written here. Choose a folder you can save to.", exception);
            }
        }

        // the text of the file: the header, then a line per participant in source order, the attributes by name;
        // here Ada got Art and Ben nothing:
        // Id;Name;Team;Option 1
        // 1;Ada;"x;y";Art
        // 2;Ben;z;
        public static string Build(AllocationInput input, AllocationResult result, int optionsPerParticipant, string separator)
        {
            var builder = new StringBuilder();
            List<string> attributeNames = input.AttributeNames.OrderBy(name => name, StringComparer.InvariantCultureIgnoreCase).ToList();

            var header = new List<string> { "Id", "Name" };
            header.AddRange(attributeNames);
            for (int number = 1; number <= optionsPerParticipant; number++) header.Add($"Option {number}");
            AppendLine(builder, header, separator);

            foreach (Participant participant in input.Participants)
            {
                var fields = new List<string> { participant.Id.ToString(CultureInfo.InvariantCulture), participant.Name.Text };
                fields.AddRange(attributeNames.Select(name => participant.Attributes[name].Text));
                fields.AddRange(result.Assignments[participant].Select(option => option.Name.Text));
                while (fields.Count < header.Count) fields.Add(string.Empty); // every line as wide as the header
                AppendLine(builder, fields, separator);
            }

            return builder.ToString();
        }

        // the file of the record beside the file at path:
        // C:\out\result.csv → C:\out\result lottery record.csv
        public static string RecordPath(string path) => Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, $"{Path.GetFileNameWithoutExtension(path)} lottery record{Path.GetExtension(path)}");

        // the text of the record file: its header, then a line per step, an empty field where a column does not apply
        public static string BuildRecord(AllocationResult result, string separator)
        {
            var builder = new StringBuilder();
            AppendLine(builder, AllocationExplanation.RecordHeader, separator);
            foreach (object?[] fields in AllocationExplanation.RecordRows(result))
            {
                AppendLine(builder, fields.Select(field => field is int number ? number.ToString(CultureInfo.InvariantCulture) : field as string ?? string.Empty), separator);
            }
            return builder.ToString();
        }


        // === private helpers ===

        // appends one line, ended by a carriage return and a line feed;
        // a field is quoted only where it holds the separator, a quote or a line break:
        // x;y      → "x;y"
        // say "hi" → "say ""hi"""
        private static void AppendLine(StringBuilder builder, IEnumerable<string> fields, string separator)
        {
            builder.AppendJoin(separator, fields.Select(field =>
                field.Contains(separator) || field.Contains('"') || field.Contains('\n') || field.Contains('\r')
                    ? $"\"{field.Replace("\"", "\"\"")}\""
                    : field));
            builder.Append("\r\n");
        }
    }
}
