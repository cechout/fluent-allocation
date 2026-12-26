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
                Rules = project.Rules with { Procedure = AllocationProcedure.RankByRank, FillFreeSeats = true, OptionsPerParticipant = 1 },
                GroupAttribute = "Group",
                Result = AllocationEngine.Allocate(project.Input, project.Rules, new Random(3))
            };

            Project back = ProjectFile.Deserialize(ProjectFile.Serialize(project));

            Assert.Equal(project.Input.Participants.Select(p => (p.Id, p.Name.Text, string.Join(",", p.Priorities))), back.Input.Participants.Select(p => (p.Id, p.Name.Text, string.Join(",", p.Priorities))));
            Assert.Equal(project.Input.Options.Select(o => (o.Id, o.Name.Text, o.Capacity)), back.Input.Options.Select(o => (o.Id, o.Name.Text, o.Capacity)));
            Assert.Equal(project.Rules, back.Rules);
            Assert.Equal("Group", back.GroupAttribute);
            Assert.Equal(
                project.Result!.Assignments.ToDictionary(pair => pair.Key.Id, pair => string.Join(",", pair.Value.Select(option => option.Id))),
                back.Result!.Assignments.ToDictionary(pair => pair.Key.Id, pair => string.Join(",", pair.Value.Select(option => option.Id))));
            Assert.Equal(project.Result.Unallocated.Select(p => p.Id), back.Result.Unallocated.Select(p => p.Id));
        }

        // a number stays a number and a date a date, so an export writes them back as they were imported
        [Fact]
        public void CellsKeepTheirType()
        {
            Project back = ProjectFile.Deserialize(ProjectFile.Serialize(Imported()));
            Participant ada = back.Input.Participants[0], ben = back.Input.Participants[1], cy = back.Input.Participants[2];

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

        // a result naming an option the project does not have is dropped rather than shown in part
        [Fact]
        public void AResultThatDoesNotFitTheDataIsDropped()
        {
            string json = ProjectFile.Serialize(Imported() with { Result = null });
            JsonNode node = JsonNode.Parse(json)!;
            node["result"] = JsonNode.Parse("{\"assignments\": {\"1\": [99]}, \"unallocated\": []}");

            Assert.Null(ProjectFile.Deserialize(node.ToJsonString()).Result);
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
