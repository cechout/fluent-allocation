using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FluentAllocation.Models;

namespace FluentAllocation.Engines
{
    // writes the result as one csv file: every participant with their attributes and the options they got, as the
    // Participants sheet of the workbook does
    //
    // separated by the list separator of the region and saved as utf-8 with a byte order mark, so Excel opens it
    // into columns and keeps every letter
    public static class ResultCsvWriter
    {
        // === public api ===

        // the record of every draw goes into a second file beside it, "<name> lottery record.csv", when there is one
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


        public static string RecordPath(string path) => Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, $"{Path.GetFileNameWithoutExtension(path)} lottery record{Path.GetExtension(path)}");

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

        // quoted only where a field holds the separator, a quote or a line break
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
