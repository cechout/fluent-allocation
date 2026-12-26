using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ClosedXML.Excel;
using FluentAllocation.Models;

namespace FluentAllocation.Engines
{
    // two csv files read into a workbook of two sheets, participants first, so the workbook reader, the layout
    // detection and the import preview work on them unchanged
    //
    // the separator is whichever of semicolon, comma and tab the first line holds most of (Excel writes the list
    // separator of the region, a semicolon in much of Europe); whole numbers become numbers, everything else text
    public static class CsvSource
    {
        // === public api ===

        public static XLWorkbook Open(string participantsPath, string optionsPath)
        {
            string participantsName = SheetName(participantsPath, "Participants");
            string optionsName = SheetName(optionsPath, "Options");
            if (string.Equals(participantsName, optionsName, StringComparison.OrdinalIgnoreCase)) (participantsName, optionsName) = ("Participants", "Options");

            var workbook = new XLWorkbook();
            Fill(workbook.AddWorksheet(participantsName), ReadText(participantsPath));
            Fill(workbook.AddWorksheet(optionsName), ReadText(optionsPath));
            return workbook;
        }

        // the fields of every line, quotes resolved; a quoted field may hold the separator and line breaks
        public static List<List<string>> Parse(string text)
        {
            char separator = Separator(text);
            var lines = new List<List<string>>();
            var line = new List<string>();
            var field = new StringBuilder();
            bool quoted = false;

            for (int index = 0; index < text.Length; index++)
            {
                char character = text[index];

                if (quoted)
                {
                    if (character != '"') field.Append(character);
                    else if (index + 1 < text.Length && text[index + 1] == '"') field.Append(text[++index]);
                    else quoted = false;
                }
                else if (character == '"') quoted = true;
                else if (character == separator)
                {
                    line.Add(field.ToString());
                    field.Clear();
                }
                else if (character == '\r' || character == '\n')
                {
                    if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n') index++;
                    line.Add(field.ToString());
                    field.Clear();
                    lines.Add(line);
                    line = new List<string>();
                }
                else field.Append(character);
            }

            if (field.Length > 0 || line.Count > 0)
            {
                line.Add(field.ToString());
                lines.Add(line);
            }

            return lines;
        }


        // === private helpers ===

        private static void Fill(IXLWorksheet sheet, string text)
        {
            List<List<string>> lines = Parse(text);

            for (int row = 0; row < lines.Count; row++)
            {
                for (int column = 0; column < lines[row].Count; column++)
                {
                    string value = lines[row][column].Trim();
                    if (value.Length == 0) continue;

                    IXLCell cell = sheet.Cell(row + 1, column + 1);
                    if (long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number)) cell.Value = number;
                    else cell.Value = value;
                }
            }
        }

        // utf-8 when the bytes are valid utf-8, else the Windows code page Excel saves plain csv in
        private static string ReadText(string path)
        {
            byte[] bytes;
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                bytes = memory.ToArray();
            }
            catch (FileNotFoundException exception)
            {
                throw new AllocationException($"The file \"{Path.GetFileName(path)}\" no longer exists. Choose it again.", exception);
            }
            catch (IOException exception)
            {
                throw new AllocationException($"The file \"{Path.GetFileName(path)}\" could not be opened: {exception.Message}", exception);
            }

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
            }
            catch (DecoderFallbackException)
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                return Encoding.GetEncoding(1252).GetString(bytes);
            }
        }

        private static char Separator(string text)
        {
            int end = text.IndexOfAny(['\r', '\n']);
            string firstLine = end < 0 ? text : text[..end];

            char best = ',';
            int most = -1;
            foreach (char candidate in new[] { ';', ',', '\t' })
            {
                int count = firstLine.Split(candidate).Length - 1;
                if (count > most)
                {
                    best = candidate;
                    most = count;
                }
            }

            return best;
        }

        // the file name as the sheet name, which the reader quotes in its messages; at most 31 characters
        private static string SheetName(string path, string fallback)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            foreach (char invalid in new[] { ':', '\\', '/', '?', '*', '[', ']' }) name = name.Replace(invalid, ' ');
            name = name.Trim().Trim('\'');
            if (name.Length > 31) name = name[..31];
            return name.Length == 0 ? fallback : name;
        }
    }
}
