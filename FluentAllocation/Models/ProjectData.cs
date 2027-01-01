using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FluentAllocation.Models
{
    // the participants and the options as the tables hold them:
    // every cell as typed, wrong ones included, so a typo survives a restart with its mark;
    // a run reads them through ToInput
    public sealed record ProjectData(IReadOnlyList<string> AttributeNames, IReadOnlyList<ParticipantEntry> Participants, IReadOnlyList<OptionEntry> Options)
    {
        public static ProjectData Empty { get; } = new ProjectData([], [], []);

        // the tables of an import;
        // each priority is named by its option, or by the Id where the name is empty or not unique:
        // the options 1 "Art" and 2 "", the priorities 2, 1 → "2", "Art"
        public static ProjectData FromInput(AllocationInput input)
        {
            HashSet<string> repeated = [.. input.Options
                .GroupBy(option => option.Name.Text.Trim(), StringComparer.CurrentCultureIgnoreCase)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)];
            Dictionary<int, string> names = input.Options
                .GroupBy(option => option.Id)
                .ToDictionary(group => group.Key, group =>
                {
                    string name = group.First().Name.Text.Trim();
                    return name.Length == 0 || repeated.Contains(name) ? Text(group.Key) : name;
                });

            return new ProjectData(
                input.AttributeNames,
                input.Participants.Select(participant => new ParticipantEntry(
                    Text(participant.Id),
                    participant.Name,
                    input.AttributeNames.Select(name => participant.Attributes[name]).ToList(),
                    participant.Priorities.Select(id => names.TryGetValue(id, out string? name) ? name : Text(id)).ToList())).ToList(),
                input.Options.Select(option => new OptionEntry(Text(option.Id), option.Name, Text(option.Capacity))).ToList());
        }

        // what a run takes:
        // - rows: those with a whole Id, the first of each Id
        // - capacity: one that is no whole number from 0 counts as 0
        // - priorities: one that names no option, or one named before, is left out
        // with the tables free of errors nothing is left out but the repeats the tables warn about
        public AllocationInput ToInput()
        {
            List<Option> options = [];
            HashSet<int> optionIds = [];
            foreach (OptionEntry entry in Options)
            {
                if (!TryWhole(entry.Id, out int id) || !optionIds.Add(id)) continue;
                options.Add(new Option(id, entry.Name, TryWhole(entry.Capacity, out int capacity) && capacity >= 0 ? capacity : 0));
            }

            List<Participant> participants = [];
            HashSet<int> participantIds = [];
            foreach (ParticipantEntry entry in Participants)
            {
                if (!TryWhole(entry.Id, out int id) || !participantIds.Add(id)) continue;

                var attributes = new Dictionary<string, SheetValue>(StringComparer.OrdinalIgnoreCase);
                for (int index = 0; index < AttributeNames.Count; index++)
                {
                    attributes[AttributeNames[index]] = index < entry.Attributes.Count ? entry.Attributes[index] : SheetValue.Empty;
                }

                List<int> priorities = [];
                foreach (string priority in entry.Priorities)
                {
                    Option? option = FindOption(options, priority);
                    if (option != null && !priorities.Contains(option.Id)) priorities.Add(option.Id);
                }

                participants.Add(new Participant(id, entry.Name, attributes, priorities));
            }

            return new AllocationInput(participants, options, AttributeNames);
        }

        // the option a priority names: by its name, or by its Id as in a workbook; the name goes first:
        // "art" → the option named "Art"
        // "2"   → the option named "2", else the option with the Id 2
        public static Option? FindOption(IEnumerable<Option> options, string text)
        {
            string trimmed = text.Trim();
            if (trimmed.Length == 0) return null;
            Option? named = options.FirstOrDefault(option => string.Equals(option.Name.Text.Trim(), trimmed, StringComparison.CurrentCultureIgnoreCase));
            if (named != null || !TryWhole(trimmed, out int id)) return named;
            return options.FirstOrDefault(option => option.Id == id);
        }

        public static bool TryWhole(string text, out int value) => int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out value);

        public static string Text(int value) => value.ToString(CultureInfo.CurrentCulture);
    }

    // a participant as typed:
    // the attributes in the order of the attribute names, the priorities rank by rank, an empty one where a rank
    // was left out
    public sealed record ParticipantEntry(string Id, SheetValue Name, IReadOnlyList<SheetValue> Attributes, IReadOnlyList<string> Priorities);

    // an option as typed
    public sealed record OptionEntry(string Id, SheetValue Name, string Capacity);
}
