using System;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using Xunit;
using static FluentAllocation.Tests.Workbooks;

namespace FluentAllocation.Tests
{
    // the csv import and export:
    // the parser, two csv files read as a source workbook, and the result written as csv
    public sealed class CsvTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "FluentAllocation.Tests", Guid.NewGuid().ToString("N"));

        public CsvTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try { Directory.Delete(_folder, true); }
            catch { /* a temp folder left behind costs nothing */ }
        }

        private string WriteFile(string name, string text, Encoding encoding)
        {
            string path = Path.Combine(_folder, name);
            File.WriteAllText(path, text, encoding);
            return path;
        }

        [Fact]
        public void QuotesSeparatorsAndLineBreaksAreParsed()
        {
            var lines = CsvSource.Parse("a;\"b;c\";\"say \"\"hi\"\"\"\r\n1;\"two\nlines\";3\n");

            Assert.Equal(new[] { "a", "b;c", "say \"hi\"" }, lines[0]);
            Assert.Equal(new[] { "1", "two\nlines", "3" }, lines[1]);
            Assert.Equal(2, lines.Count);
        }

        [Fact]
        public void TheSeparatorIsTakenFromTheFirstLine()
        {
            Assert.Equal(new[] { "a", "b", "c" }, CsvSource.Parse("a,b,c")[0]);
            Assert.Equal(new[] { "a", "b", "c,d" }, CsvSource.Parse("a\tb\tc,d")[0]);
        }

        // digits with a leading zero stay text, so a name keeps its zeros; as an Id they still read as their number
        [Fact]
        public void ALeadingZeroIsKept()
        {
            string people = WriteFile("people.csv", "Id;Name;Priority 1\r\n01;007;1\r\n", new UTF8Encoding(false));
            string things = WriteFile("things.csv", "Id;Name;Capacity\r\n1;0815;1\r\n", new UTF8Encoding(false));

            using XLWorkbook workbook = CsvSource.Open(people, things);
            AllocationInput input = SourceWorkbookReader.Read(workbook, SourceWorkbookReader.Detect(workbook, 0));

            Assert.Equal(1, input.Participants[0].Id);
            Assert.Equal("007", input.Participants[0].Name.Text);
            Assert.Equal("0815", input.Options[0].Name.Text);
            Assert.Equal(new[] { 1 }, input.Participants[0].Priorities);
        }

        // Excel saves plain csv in the Windows code page; the umlauts have to arrive
        [Fact]
        public void TwoFilesBecomeAWorkbookTheReaderUnderstands()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            string people = WriteFile("people.csv", "Id;Name;Team;Priority 1;Priority 2\r\n1;Jürgen;Süd;2;1\r\n2;Ada;Nord;1;\r\n", Encoding.GetEncoding(1252));
            string things = WriteFile("things.csv", "Id,Name,Capacity\n1,Art,1\n2,Music,2\n", new UTF8Encoding(true));

            using XLWorkbook workbook = CsvSource.Open(people, things);
            SourceLayout layout = SourceWorkbookReader.Detect(workbook, SourceWorkbookReader.GuessAttributeCount(workbook));
            AllocationInput input = SourceWorkbookReader.Read(workbook, layout);

            Assert.Equal((2, 2, 1, 2), (layout.ParticipantCount, layout.OptionCount, layout.AttributeCount, layout.PriorityCount));
            Assert.Equal("Jürgen", input.Participants[0].Name.Text);
            Assert.Equal("Süd", input.Participants[0].Attributes["Team"].Text);
            Assert.Equal(new[] { 2, 1 }, input.Participants[0].Priorities);
            Assert.Equal(new[] { 1 }, input.Participants[1].Priorities);
            Assert.Equal(2, input.Options[1].Capacity);
        }

        [Fact]
        public void TheResultCsvHasEveryParticipantWithTheirOptions()
        {
            object?[][] participants = { Row(1, "Ada", "x;y", 1), Row(2, "Ben", "z", 1) };
            object?[][] options = { Row(1, "Art", 1) };
            using XLWorkbook workbook = Source(participants, options, new[] { "Team" });
            AllocationInput input = SourceWorkbookReader.Read(workbook, Layout(participants, options, 1));
            AllocationResult result = AllocationEngine.Allocate(input, new AllocationRules { PriorityCount = 1, OptionsPerParticipant = 1 }, new Random(1));

            string[] lines = ResultCsvWriter.Build(input, result, 1, ";").Split("\r\n");

            Assert.Equal("Id;Name;Team;Option 1", lines[0]);
            Assert.StartsWith("1;Ada;\"x;y\";", lines[1]);
            Assert.StartsWith("2;Ben;z;", lines[2]);
            Assert.Single(new[] { lines[1], lines[2] }, line => line.EndsWith(";Art"));
        }
    }
}
