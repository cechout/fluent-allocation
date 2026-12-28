using System.Collections.Generic;
using System.Linq;

namespace FluentAllocation.Models
{
    // the last run as the project keeps it:
    // by Id, so it outlives an edit of the data; DataChanged says the participants or the options were edited since
    public sealed record ProjectResult(IReadOnlyDictionary<int, IReadOnlyList<int>> Assignments, IReadOnlyList<int> Unallocated, bool DataChanged = false)
    {
        public static ProjectResult From(AllocationResult result)
        {
            return new ProjectResult(
                result.Assignments.ToDictionary(pair => pair.Key.Id, pair => (IReadOnlyList<int>)pair.Value.Select(option => option.Id).ToList()),
                result.Unallocated.Select(participant => participant.Id).ToList());
        }

        // the participants who got all their options in the run
        public int Complete => Assignments.Count - Unallocated.Count;

        // the result over the data as it is now: a participant or an option the run did not know gets nothing, one
        // that is gone is left out
        public AllocationResult For(AllocationInput input)
        {
            Dictionary<int, Option> options = input.Options.ToDictionary(option => option.Id);
            HashSet<int> unallocated = [.. Unallocated];

            var assignments = input.Participants.ToDictionary(
                participant => participant,
                participant => (IReadOnlyList<Option>)(Assignments.TryGetValue(participant.Id, out IReadOnlyList<int>? ids)
                    ? ids.Where(options.ContainsKey).Select(id => options[id]).ToList()
                    : []));

            return new AllocationResult(assignments, input.Participants.Where(participant => unallocated.Contains(participant.Id)).ToList());
        }
    }
}
