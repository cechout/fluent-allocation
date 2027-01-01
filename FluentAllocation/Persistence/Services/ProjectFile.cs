using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClosedXML.Excel;
using FluentAllocation.Models;
using FluentAllocation.Persistence.Models;

namespace FluentAllocation.Persistence.Services
{
    // reads and writes .allocation files:
    // json in the shape of ProjectFileData, mapped to and from a Project;
    // a file of a newer format than this build knows is refused rather than read wrong
    public static class ProjectFile
    {
        // === fields ===

        public const string Extension = ".allocation";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter(), new TextConverter() }
        };


        // === public api ===

        // the data as read, with the fields this build does not know kept for the next save
        public static (Project Project, ProjectFileData Data) Load(string path)
        {
            ProjectFileData? data;
            try
            {
                data = JsonSerializer.Deserialize<ProjectFileData>(File.ReadAllText(path), JsonOptions);
            }
            catch (FileNotFoundException exception)
            {
                throw new AllocationException("The project file no longer exists.", exception);
            }
            catch (JsonException exception)
            {
                throw new AllocationException("The project file is damaged and could not be read.", exception);
            }
            catch (IOException exception)
            {
                throw new AllocationException($"The project file could not be opened: {exception.Message}", exception);
            }

            if (data == null) throw new AllocationException("The project file is empty.");
            if (data.FormatVersion > ProjectFileData.CurrentFormatVersion)
            {
                throw new AllocationException("The project was saved by a newer version of Fluent Allocation. Update the app to open it.");
            }

            return (ToProject(data), data);
        }

        // writes the project through a temp file, so a crash mid write never leaves half a project behind;
        // previous keeps the fields a newer version wrote
        public static ProjectFileData Save(string path, Project project, ProjectFileData? previous = null)
        {
            ProjectFileData data = ToData(project, previous);
            string tempPath = path + ".tmp";

            try
            {
                File.WriteAllText(tempPath, JsonSerializer.Serialize(data, JsonOptions));
                File.Move(tempPath, path, overwrite: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new AllocationException($"The project could not be saved: {exception.Message}", exception);
            }

            return data;
        }

        public static string Serialize(Project project) => JsonSerializer.Serialize(ToData(project, null), JsonOptions);

        public static Project Deserialize(string json) => ToProject(JsonSerializer.Deserialize<ProjectFileData>(json, JsonOptions)!);


        // === mapping ===

        // the project of a file:
        // - a procedure this build does not know reads as the lottery number
        // - the group attribute takes the spelling of its attribute name, and is none where no attribute has the name:
        //   "class" → "Class"
        private static Project ToProject(ProjectFileData data)
        {
            if (data.FormatVersion < 2) NamePriorities(data);

            var participants = data.Participants.Select(participant => new ParticipantEntry(
                participant.Id,
                ToValue(participant.Name),
                data.AttributeNames.Select(name => participant.Attributes.TryGetValue(name, out CellData? cell) ? ToValue(cell) : SheetValue.Empty).ToList(),
                participant.Priorities)).ToList();
            var options = data.Options.Select(option => new OptionEntry(option.Id, ToValue(option.Name), option.Capacity)).ToList();

            return new Project
            {
                Data = new ProjectData(data.AttributeNames, participants, options),
                Rules = new AllocationRules
                {
                    PriorityCount = data.Settings.PriorityCount,
                    CountedWishes = data.Settings.CountedWishes,
                    OptionsPerParticipant = data.Settings.OptionsPerParticipant,
                    Procedure = Enum.IsDefined(data.Settings.Procedure) ? data.Settings.Procedure : AllocationProcedure.LotteryNumber,
                    FillFreeSeats = data.Settings.FillFreeSeats
                },
                GroupAttribute = data.AttributeNames.FirstOrDefault(name => string.Equals(name, data.Settings.GroupAttribute, StringComparison.OrdinalIgnoreCase)),
                FixedSeed = data.Settings.FixedSeed,
                Result = data.Result == null ? null : new ProjectResult(
                    data.Result.Assignments.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<int>)pair.Value),
                    data.Result.Unallocated,
                    data.Result.DataChanged,
                    data.Result.Seed,
                    data.Result.LotteryNumbers)
                {
                    Pinned = (data.Result.Pinned ?? []).ToDictionary(pair => pair.Key, pair => (IReadOnlyList<int>)pair.Value),
                    ByHand = (data.Result.ByHand ?? []).ToDictionary(pair => pair.Key, pair => (IReadOnlyList<int>)pair.Value)
                }
            };
        }

        // format 1 named a priority by the Id of its option; the tables show names, as an import does:
        // the options 1 "Art" and 2 "", the priorities 2, 1 → "2", "Art"
        private static void NamePriorities(ProjectFileData data)
        {
            List<Option> options = [];
            foreach (OptionData option in data.Options)
            {
                if (ProjectData.TryWhole(option.Id, out int id)) options.Add(new Option(id, ToValue(option.Name), 0));
            }
            List<Participant> participants = [.. data.Participants.Select(participant => new Participant(
                0, SheetValue.Empty, new Dictionary<string, SheetValue>(),
                participant.Priorities.Select(priority => ProjectData.TryWhole(priority, out int id) ? id : 0).ToList()))];

            ProjectData named = ProjectData.FromInput(new AllocationInput(participants, options, []));
            for (int index = 0; index < data.Participants.Count; index++) data.Participants[index].Priorities = [.. named.Participants[index].Priorities];
        }

        // the file of a project;
        // previous hands over the fields this build does not know, those of a participant or an option by its Id
        private static ProjectFileData ToData(Project project, ProjectFileData? previous)
        {
            Dictionary<string, ParticipantData> previousParticipants = previous?.Participants.GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First()) ?? [];
            Dictionary<string, OptionData> previousOptions = previous?.Options.GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First()) ?? [];
            ProjectData data = project.Data;

            return new ProjectFileData
            {
                AttributeNames = data.AttributeNames.ToList(),
                Participants = data.Participants.Select(participant => new ParticipantData
                {
                    Id = participant.Id,
                    Name = ToCell(participant.Name),
                    Attributes = data.AttributeNames
                        .Select((name, index) => (name, value: index < participant.Attributes.Count ? participant.Attributes[index] : SheetValue.Empty))
                        .ToDictionary(pair => pair.name, pair => ToCell(pair.value)),
                    Priorities = participant.Priorities.ToList(),
                    Unknown = previousParticipants.GetValueOrDefault(participant.Id)?.Unknown
                }).ToList(),
                Options = data.Options.Select(option => new OptionData
                {
                    Id = option.Id,
                    Name = ToCell(option.Name),
                    Capacity = option.Capacity,
                    Unknown = previousOptions.GetValueOrDefault(option.Id)?.Unknown
                }).ToList(),
                Settings = new SettingsData
                {
                    PriorityCount = project.Rules.PriorityCount,
                    CountedWishes = project.Rules.CountedWishes,
                    OptionsPerParticipant = project.Rules.OptionsPerParticipant,
                    Procedure = project.Rules.Procedure,
                    FillFreeSeats = project.Rules.FillFreeSeats,
                    GroupAttribute = project.GroupAttribute,
                    FixedSeed = project.FixedSeed,
                    Unknown = previous?.Settings.Unknown
                },
                Result = project.Result == null ? null : new ResultData
                {
                    Assignments = project.Result.Assignments.ToDictionary(pair => pair.Key, pair => pair.Value.ToList()),
                    Unallocated = project.Result.Unallocated.ToList(),
                    DataChanged = project.Result.DataChanged,
                    Seed = project.Result.Seed,
                    LotteryNumbers = project.Result.LotteryNumbers?.ToDictionary(pair => pair.Key, pair => pair.Value),
                    Pinned = project.Result.Pinned.Count == 0 ? null : project.Result.Pinned.ToDictionary(pair => pair.Key, pair => pair.Value.ToList()),
                    ByHand = project.Result.ByHand.Count == 0 ? null : project.Result.ByHand.ToDictionary(pair => pair.Key, pair => pair.Value.ToList()),
                    Unknown = previous?.Result?.Unknown
                },
                Unknown = previous?.Unknown
            };
        }

        private static CellData ToCell(SheetValue value)
        {
            XLCellValue raw = value.Value;
            return new CellData
            {
                Text = value.Text,
                Number = raw.IsNumber ? raw.GetNumber() : null,
                Boolean = raw.IsBoolean ? raw.GetBoolean() : null,
                DateTime = raw.IsDateTime ? raw.GetDateTime() : null,
                TimeSpan = raw.IsTimeSpan ? raw.GetTimeSpan() : null
            };
        }

        // the typed value where the cell has one, else its text; a cell without text is an empty cell
        private static SheetValue ToValue(CellData cell)
        {
            if (cell.Number is double number) return new SheetValue(cell.Text, number);
            if (cell.Boolean is bool boolean) return new SheetValue(cell.Text, boolean);
            if (cell.DateTime is DateTime dateTime) return new SheetValue(cell.Text, dateTime);
            if (cell.TimeSpan is TimeSpan timeSpan) return new SheetValue(cell.Text, timeSpan);
            return cell.Text.Length == 0 ? SheetValue.Empty : new SheetValue(cell.Text, cell.Text);
        }

        // reads a number where text is expected as its text, so a file of format 1 opens:
        // "id": 1 → "1"
        private sealed class TextConverter : JsonConverter<string>
        {
            public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                if (reader.TokenType != JsonTokenType.Number) return reader.GetString();
                return reader.TryGetInt64(out long whole) ? whole.ToString(CultureInfo.CurrentCulture) : reader.GetDouble().ToString(CultureInfo.CurrentCulture);
            }

            public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
        }
    }
}
