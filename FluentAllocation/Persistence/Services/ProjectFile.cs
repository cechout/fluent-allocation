using System;
using System.Collections.Generic;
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
    // json in the shape of ProjectFileData, mapped to and from a Project; a file of a newer format than this build
    // knows is refused rather than read wrong
    public static class ProjectFile
    {
        // === fields ===

        public const string Extension = ".allocation";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() }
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

        // through a temp file, so a crash mid write never leaves half a project behind; previous keeps the fields
        // a newer version wrote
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

        private static Project ToProject(ProjectFileData data)
        {
            var options = data.Options.Select(option => new Option(option.Id, ToValue(option.Name), option.Capacity)).ToList();
            var participants = data.Participants.Select(participant => new Participant(
                participant.Id,
                ToValue(participant.Name),
                data.AttributeNames.ToDictionary(
                    name => name,
                    name => participant.Attributes.TryGetValue(name, out CellData? cell) ? ToValue(cell) : SheetValue.Empty,
                    StringComparer.OrdinalIgnoreCase),
                participant.Priorities)).ToList();
            var input = new AllocationInput(participants, options, data.AttributeNames);

            return new Project
            {
                Input = input,
                Rules = new AllocationRules
                {
                    PriorityCount = data.Settings.PriorityCount,
                    OptionsPerParticipant = data.Settings.OptionsPerParticipant,
                    Procedure = Enum.IsDefined(data.Settings.Procedure) ? data.Settings.Procedure : AllocationProcedure.LotteryNumber,
                    FillFreeSeats = data.Settings.FillFreeSeats
                },
                GroupAttribute = data.AttributeNames.FirstOrDefault(name => string.Equals(name, data.Settings.GroupAttribute, StringComparison.OrdinalIgnoreCase)),
                Result = data.Result == null ? null : ToResult(data.Result, participants, options)
            };
        }

        // a result that names an Id the project no longer has is dropped as a whole rather than shown half
        private static AllocationResult? ToResult(ResultData data, List<Participant> participants, List<Option> options)
        {
            Dictionary<int, Participant> participantsById = participants.ToDictionary(participant => participant.Id);
            Dictionary<int, Option> optionsById = options.ToDictionary(option => option.Id);

            if (data.Assignments.Keys.Any(id => !participantsById.ContainsKey(id))
                || data.Assignments.Values.SelectMany(ids => ids).Any(id => !optionsById.ContainsKey(id))
                || data.Unallocated.Any(id => !participantsById.ContainsKey(id)))
            {
                return null;
            }

            var assignments = participants.ToDictionary(
                participant => participant,
                participant => (IReadOnlyList<Option>)(data.Assignments.TryGetValue(participant.Id, out List<int>? ids) ? ids.Select(id => optionsById[id]).ToList() : []));

            return new AllocationResult(assignments, data.Unallocated.Select(id => participantsById[id]).ToList());
        }

        private static ProjectFileData ToData(Project project, ProjectFileData? previous)
        {
            Dictionary<int, ParticipantData> previousParticipants = previous?.Participants.GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First()) ?? [];
            Dictionary<int, OptionData> previousOptions = previous?.Options.GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First()) ?? [];

            return new ProjectFileData
            {
                AttributeNames = project.Input.AttributeNames.ToList(),
                Participants = project.Input.Participants.Select(participant => new ParticipantData
                {
                    Id = participant.Id,
                    Name = ToCell(participant.Name),
                    Attributes = project.Input.AttributeNames.ToDictionary(name => name, name => ToCell(participant.Attributes[name])),
                    Priorities = participant.Priorities.ToList(),
                    Unknown = previousParticipants.GetValueOrDefault(participant.Id)?.Unknown
                }).ToList(),
                Options = project.Input.Options.Select(option => new OptionData
                {
                    Id = option.Id,
                    Name = ToCell(option.Name),
                    Capacity = option.Capacity,
                    Unknown = previousOptions.GetValueOrDefault(option.Id)?.Unknown
                }).ToList(),
                Settings = new SettingsData
                {
                    PriorityCount = project.Rules.PriorityCount,
                    OptionsPerParticipant = project.Rules.OptionsPerParticipant,
                    Procedure = project.Rules.Procedure,
                    FillFreeSeats = project.Rules.FillFreeSeats,
                    GroupAttribute = project.GroupAttribute,
                    Unknown = previous?.Settings.Unknown
                },
                Result = project.Result == null ? null : new ResultData
                {
                    Assignments = project.Result.Assignments.ToDictionary(pair => pair.Key.Id, pair => pair.Value.Select(option => option.Id).ToList()),
                    Unallocated = project.Result.Unallocated.Select(participant => participant.Id).ToList(),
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

        private static SheetValue ToValue(CellData cell)
        {
            if (cell.Number is double number) return new SheetValue(cell.Text, number);
            if (cell.Boolean is bool boolean) return new SheetValue(cell.Text, boolean);
            if (cell.DateTime is DateTime dateTime) return new SheetValue(cell.Text, dateTime);
            if (cell.TimeSpan is TimeSpan timeSpan) return new SheetValue(cell.Text, timeSpan);
            return cell.Text.Length == 0 ? SheetValue.Empty : new SheetValue(cell.Text, cell.Text);
        }
    }
}
