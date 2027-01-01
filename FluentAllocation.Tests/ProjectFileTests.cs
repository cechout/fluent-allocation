using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using FluentAllocation.Persistence.Services;
using Xunit;
using static FluentAllocation.Tests.Workbooks;

namespace FluentAllocation.Tests
{
    // the project file:
    // what a round trip through json keeps, which files of another format open, and which files are refused
    public sealed class ProjectFileTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "FluentAllocation.Tests", Guid.NewGuid().ToString("N"));

        public ProjectFileTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try { Directory.Delete(_folder, true); }
            catch { /* a temp folder left behind costs nothing */ }
        }

        private static Project Imported()
        {
            object?[][] participants = { Row(1, "Ada", 12.0, 2, 1), Row(2, "Ben", new DateTime(2026, 5, 1), 1, 2), Row(3, null, "10b", 1) };
            object?[][] options = { Row(1, "Art", 1), Row(2, "Music", 2) };
            using XLWorkbook workbook = Source(participants, options, new[] { "Group" });
            SourceLayout layout = Layout(participants, options, 1);
            return Project.FromImport(SourceWorkbookReader.Read(workbook, layout), layout);
        }

        [Fact]
        public void AProjectSurvivesTheRoundTrip()
        {
            Project project = Imported();
            project = project with
            {
                Rules = project.Rules with { Procedure = AllocationProcedure.RankByRank, FillFreeSeats = true, OptionsPerParticipant = 1, CountedWishes = 1 },
                GroupAttribute = "Group",
                FixedSeed = 7,
                Result = ProjectResult.From(AllocationEngine.Allocate(project.Data.ToInput(), project.Rules, new Random(3)))
            };

            Project back = ProjectFile.Deserialize(ProjectFile.Serialize(project));

            Assert.Equal(project.Data.Participants.Select(p => (p.Id, p.Name.Text, string.Join(",", p.Priorities))), back.Data.Participants.Select(p => (p.Id, p.Name.Text, string.Join(",", p.Priorities))));
            Assert.Equal(project.Data.Options.Select(o => (o.Id, o.Name.Text, o.Capacity)), back.Data.Options.Select(o => (o.Id, o.Name.Text, o.Capacity)));
            Assert.Equal(new[] { "Music,Art", "Art,Music", "Art" }, back.Data.Participants.Select(p => string.Join(",", p.Priorities)));
            Assert.Equal(project.Rules, back.Rules);
            Assert.Equal("Group", back.GroupAttribute);
            Assert.Equal(7, back.FixedSeed);
            Assert.Equal(
                project.Result!.Assignments.ToDictionary(pair => pair.Key, pair => string.Join(",", pair.Value)),
                back.Result!.Assignments.ToDictionary(pair => pair.Key, pair => string.Join(",", pair.Value)));
            Assert.Equal(project.Result.Unallocated, back.Result.Unallocated);
        }

        // wrong cells are kept as typed, so a typo survives a restart with its mark
        [Fact]
        public void WrongCellsSurviveTheRoundTrip()
        {
            Project project = Imported();
            ProjectData data = project.Data with
            {
                Options = [new OptionEntry("1", new SheetValue("Art", "Art"), "four"), new OptionEntry("", SheetValue.Empty, "")],
                Participants = [project.Data.Participants[0] with { Id = "x1", Priorities = ["Dance", "", "Art"] }]
            };

            Project back = ProjectFile.Deserialize(ProjectFile.Serialize(project with { Data = data }));

            Assert.Equal(new[] { ("1", "four"), ("", "") }, back.Data.Options.Select(o => (o.Id, o.Capacity)));
            Assert.Equal("x1", back.Data.Participants[0].Id);
            Assert.Equal(new[] { "Dance", "", "Art" }, back.Data.Participants[0].Priorities);
        }

        // format 1 had numbers and named a priority by the Id of its option
        [Fact]
        public void AFileOfFormatOneOpensWithNamedPriorities()
        {
            const string json = """
                {
                  "formatVersion": 1,
                  "attributeNames": [],
                  "participants": [ { "id": 1, "name": { "text": "Ada" }, "attributes": {}, "priorities": [2, 1] } ],
                  "options": [ { "id": 1, "name": { "text": "Art" }, "capacity": 1 }, { "id": 2, "name": { "text": "" }, "capacity": 2 } ],
                  "settings": { "priorityCount": 2 }
                }
                """;

            Project project = ProjectFile.Deserialize(json);

            Assert.Equal("1", project.Data.Participants[0].Id);
            Assert.Equal(new[] { "2", "Art" }, project.Data.Participants[0].Priorities);
            Assert.Equal(new[] { "1", "2" }, project.Data.Options.Select(o => o.Capacity));
        }

        // a number stays a number and a date a date, so an export writes them back as they were imported
        [Fact]
        public void CellsKeepTheirType()
        {
            Project back = ProjectFile.Deserialize(ProjectFile.Serialize(Imported()));
            AllocationInput input = back.Data.ToInput();
            Participant ada = input.Participants[0], ben = input.Participants[1], cy = input.Participants[2];

            Assert.True(ada.Attributes["Group"].Value.IsNumber);
            Assert.Equal(12.0, ada.Attributes["Group"].Value.GetNumber());
            Assert.True(ben.Attributes["group"].Value.IsDateTime);
            Assert.True(cy.Attributes["Group"].Value.IsText);
            Assert.True(cy.Name.Value.IsBlank);
        }

        [Fact]
        public void FieldsOfANewerVersionSurviveASave()
        {
            string path = Path.Combine(_folder, "p.allocation");
            ProjectFile.Save(path, Imported());
            JsonNode json = JsonNode.Parse(File.ReadAllText(path))!;
            json["future"] = "kept";
            json["participants"]![0]!["note"] = "also kept";
            json["settings"]!["mode"] = 7;
            File.WriteAllText(path, json.ToJsonString());

            (Project project, var data) = ProjectFile.Load(path);
            ProjectFile.Save(path, project with { GroupAttribute = "Group" }, data);

            JsonNode saved = JsonNode.Parse(File.ReadAllText(path))!;
            Assert.Equal("kept", (string?)saved["future"]);
            Assert.Equal("also kept", (string?)saved["participants"]![0]!["note"]);
            Assert.Equal(7, (int?)saved["settings"]!["mode"]);
            Assert.Equal("Group", (string?)saved["settings"]!["groupAttribute"]);
        }

        [Fact]
        public void ANewerFormatIsRefused()
        {
            string path = Path.Combine(_folder, "p.allocation");
            File.WriteAllText(path, "{\"formatVersion\": 99}");

            var error = Assert.Throws<AllocationException>(() => ProjectFile.Load(path));
            Assert.Equal("The project was saved by a newer version of Fluent Allocation. Update the app to open it.", error.Message);
        }

        [Fact]
        public void ADamagedFileIsAnError()
        {
            string path = Path.Combine(_folder, "p.allocation");
            File.WriteAllText(path, "{ not json");

            var error = Assert.Throws<AllocationException>(() => ProjectFile.Load(path));
            Assert.Equal("The project file is damaged and could not be read.", error.Message);
        }

        // a result naming an option that is not in the project keeps the rest; the option is left out
        [Fact]
        public void AResultOverChangedDataLeavesOutWhatIsGone()
        {
            string json = ProjectFile.Serialize(Imported() with { Result = null });
            JsonNode node = JsonNode.Parse(json)!;
            node["result"] = JsonNode.Parse("{\"assignments\": {\"1\": [99, 2], \"7\": [1]}, \"unallocated\": [7]}");

            Project project = ProjectFile.Deserialize(node.ToJsonString());
            AllocationInput input = project.Data.ToInput();
            AllocationResult result = project.Result!.Drawn(input);

            Assert.Equal(new[] { 2 }, result.Assignments[input.Participants[0]].Select(option => option.Id));
            Assert.Empty(result.Assignments[input.Participants[1]]);
            Assert.Empty(result.Unallocated);
        }

        // the options set by hand, kept before the run and changed after it, come back from the file
        [Fact]
        public void TheOptionsSetByHandSurviveTheFile()
        {
            string json = ProjectFile.Serialize(Imported() with { Result = null });
            JsonNode node = JsonNode.Parse(json)!;
            node["result"] = JsonNode.Parse("{\"assignments\": {\"1\": [1], \"2\": [2]}, \"unallocated\": [], \"pinned\": {\"2\": [2]}, \"byHand\": {\"1\": [2]}}");

            Project project = ProjectFile.Deserialize(node.ToJsonString());
            Project again = ProjectFile.Deserialize(ProjectFile.Serialize(project));

            Assert.Equal(new[] { 2 }, again.Result!.Pinned[2]);
            Assert.Equal(new[] { 2 }, again.Result.ByHand[1]);
            Assert.Equal(new[] { 2 }, again.Result.SetByHand(2));
        }

        [Fact]
        public void SavingLeavesNoTempFileBehind()
        {
            string path = Path.Combine(_folder, "p.allocation");
            ProjectFile.Save(path, Imported());

            Assert.Equal(new[] { "p.allocation" }, Directory.GetFiles(_folder).Select(Path.GetFileName));
        }
    }
}
