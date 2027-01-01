using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAllocation.Models;

namespace FluentAllocation.Persistence.Models
{
    // the shape of an .allocation file; the initial values are the defaults
    //
    // every class but CellData keeps the fields it does not know in Unknown and writes them back, so a file saved by a newer
    // version survives being opened and saved by an older one
    //
    // format 2 keeps the tables as typed: Ids, capacities and priorities are text;
    // format 1 had them as numbers and named a priority by the Id of its option
    public class ProjectFileData
    {
        public const int CurrentFormatVersion = 2;

        public int FormatVersion { get; set; } = CurrentFormatVersion;
        public List<string> AttributeNames { get; set; } = [];
        public List<ParticipantData> Participants { get; set; } = [];
        public List<OptionData> Options { get; set; } = [];
        public SettingsData Settings { get; set; } = new SettingsData();
        public ResultData? Result { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Unknown { get; set; }
    }

    // a participant as typed: the attributes by attribute name, the priorities rank by rank
    public class ParticipantData
    {
        public string Id { get; set; } = string.Empty;
        public CellData Name { get; set; } = new CellData();
        public Dictionary<string, CellData> Attributes { get; set; } = [];
        public List<string> Priorities { get; set; } = [];

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Unknown { get; set; }
    }

    // an option as typed
    public class OptionData
    {
        public string Id { get; set; } = string.Empty;
        public CellData Name { get; set; } = new CellData();
        public string Capacity { get; set; } = string.Empty;

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Unknown { get; set; }
    }

    // a cell as it was imported:
    // the text it shows, and the typed value when it was not text, so an export writes a number back as a number
    // and a date as a date:
    // the number 12  → { "text": "12", "number": 12 }
    // the text "Ada" → { "text": "Ada" }
    public class CellData
    {
        public string Text { get; set; } = string.Empty;

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Number { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Boolean { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public System.DateTime? DateTime { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public System.TimeSpan? TimeSpan { get; set; }
    }

    // how the project allocates, and what its export is grouped by
    public class SettingsData
    {
        public int PriorityCount { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? CountedWishes { get; set; } // null: every priority counts

        public int OptionsPerParticipant { get; set; } = 1;
        public AllocationProcedure Procedure { get; set; } = AllocationProcedure.LotteryNumber;
        public bool FillFreeSeats { get; set; }
        public string? GroupAttribute { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? FixedSeed { get; set; } // null: a fresh seed for every run

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Unknown { get; set; }
    }

    // the last run, by Id: who got which options, in the order given, and who is still short
    public class ResultData
    {
        public Dictionary<int, List<int>> Assignments { get; set; } = [];
        public List<int> Unallocated { get; set; } = [];

        // the participants or the options were edited after the run
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool DataChanged { get; set; }

        // the seed the run drew with, and the drawn order by participant Id (none for rank by rank)
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Seed { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<int, int>? LotteryNumbers { get; set; }

        // the options set by hand, by participant Id: reserved before the run drew, and changed after it
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<int, List<int>>? Pinned { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<int, List<int>>? ByHand { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Unknown { get; set; }
    }
}
