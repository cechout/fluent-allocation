using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FluentAllocation.Models;

namespace FluentAllocation.Engines
{
    public enum ReasonKind
    {
        Granted, // the wish or a free seat was given
        Missed, // full, or not drawn
        Unused, // not needed any more
        ByHand, // an option set by hand
        Chosen // who got an option, in the color of the choice it was for them
    }

    // one line of why: the wish ("1st Week 30") and what came of it ("full"), with the number of the wish and its
    // title on their own for a box per wish
    // (Choice is the kind of choice a Chosen line was: the rank of the wish, or a free seat)
    public sealed record ReasonLine(string Label, string Status, string Number, string Title, ReasonKind Kind, int Choice = 0)
    {
        public string Text => $"{Label}: {Status}";
    }

    // why every participant got what they got, read from the record of the run
    //
    // a project keeps only who got what and the seed; the record comes back by running the lottery again with that
    // seed, and is trusted only when the run comes out exactly as stored
    public static class AllocationExplanation
    {
        // === public api ===

        // the run again with its seed, or null when there is no seed or the data or the rules changed what it gives
        public static AllocationResult? Reproduce(AllocationInput input, AllocationRules rules, ProjectResult saved)
        {
            if (saved.Seed is not int seed) return null;
            AllocationResult again;
            try
            {
                again = AllocationEngine.Allocate(input, rules, new Random(seed), saved.Pinned);
            }
            catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException)
            {
                return null; // a priority to an option that is gone
            }
            return Same(ProjectResult.From(again, seed, saved.Pinned), saved) ? again : null;
        }

        // one line per wish that counts, in their order ("1st Week 30: full"), then the free seats drawn and what is
        // still missing
        // one line per counted wish, nothing else: what came beside the wishes (a free seat, the places still missing)
        // is said by Summary
        public static IReadOnlyList<ReasonLine> Lines(Participant participant, AllocationRules rules, AllocationResult run, IReadOnlyDictionary<int, Option> options)
        {
            List<DrawEntry> own = [.. run.Record.Where(entry => entry.Participant == participant)];
            var lines = new List<ReasonLine>();

            List<int> wishes = [.. participant.Priorities.Take(rules.WishesThatCount)];
            for (int rank = 0; rank < wishes.Count; rank++)
            {
                if (!options.TryGetValue(wishes[rank], out Option? option)) continue;
                DrawEntry? last = own.LastOrDefault(entry => entry.Rank == rank);
                ReasonKind kind = last?.Outcome switch
                {
                    DrawOutcome.Granted or DrawOutcome.Drawn => ReasonKind.Granted,
                    DrawOutcome.Full or DrawOutcome.NotDrawn => ReasonKind.Missed,
                    _ => ReasonKind.Unused
                };
                lines.Add(new ReasonLine($"{Ordinal(rank + 1)} {option.Name.Text}", Status(last), (rank + 1).ToString(CultureInfo.CurrentCulture), option.Name.Text, kind));
            }
            return lines;
        }

        // how much a participant got against what they need: "1/1", "0/2", with the free seats drawn ("1/1, Week 30
        // as a free seat")
        public static string Summary(Participant participant, AllocationResult run, int needed)
        {
            int got = run.Assignments[participant].Count;
            string text = $"{got.ToString(CultureInfo.CurrentCulture)}/{Math.Max(needed, got).ToString(CultureInfo.CurrentCulture)}";
            List<string> free = [.. run.Record.Where(entry => entry.Participant == participant && entry.Outcome == DrawOutcome.FreeSeat).Select(entry => entry.Option.Name.Text)];
            return free.Count == 0 ? text : $"{text}, {string.Join(", ", free)} as a free seat";
        }

        // the record as a table for the exports: one row per step, numbers as numbers, an empty cell where a column
        // does not apply
        public static IReadOnlyList<string> RecordHeader { get; } = ["Round", "Participant Id", "Participant", "Lottery number", "Wish", "Option", "Outcome", "Applicants", "Seats"];

        public static IEnumerable<object?[]> RecordRows(AllocationResult run)
        {
            foreach (DrawEntry entry in run.Record)
            {
                bool counted = entry.Outcome is DrawOutcome.Drawn or DrawOutcome.NotDrawn || entry.Outcome == DrawOutcome.Full && entry.Applicants > 0;
                yield return
                [
                    entry.Round,
                    entry.Participant.Id,
                    entry.Participant.Name.Text,
                    run.LotteryNumbers != null && run.LotteryNumbers.TryGetValue(entry.Participant, out int number) ? number : null,
                    entry.Rank is int rank ? Ordinal(rank + 1) : "Free seat",
                    entry.Option.Name.Text,
                    OutcomeText(entry.Outcome),
                    counted ? entry.Applicants : null,
                    counted ? entry.Seats : null
                ];
            }
        }

        public static string OutcomeText(DrawOutcome outcome) => outcome switch
        {
            DrawOutcome.Granted => "Granted",
            DrawOutcome.Full => "Full",
            DrawOutcome.Drawn => "Drawn",
            DrawOutcome.NotDrawn => "Not drawn",
            _ => "Free seat"
        };

        // 1st, 2nd, 3rd, 4th, 11th, 21st
        public static string Ordinal(int number)
        {
            int lastTwo = number % 100;
            string suffix = lastTwo is >= 11 and <= 13 ? "th" : (number % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
            return $"{number.ToString(System.Globalization.CultureInfo.CurrentCulture)}{suffix}";
        }


        // === private helpers ===

        private static string Status(DrawEntry? entry) => entry?.Outcome switch
        {
            DrawOutcome.Granted => "granted",
            DrawOutcome.Full => "full",
            DrawOutcome.Drawn => $"drawn, {entry.Applicants} for {Seats(entry.Seats)}",
            DrawOutcome.NotDrawn => $"not drawn, {entry.Applicants} for {Seats(entry.Seats)}",
            _ => "not needed"
        };

        private static string Seats(int seats) => seats == 1 ? "1 seat" : $"{seats} seats";

        // the same participants got the same options in the same order, with the same numbers
        private static bool Same(ProjectResult again, ProjectResult saved)
        {
            if (again.Assignments.Count != saved.Assignments.Count) return false;
            foreach ((int id, IReadOnlyList<int> given) in again.Assignments)
            {
                if (!saved.Assignments.TryGetValue(id, out IReadOnlyList<int>? stored) || !given.SequenceEqual(stored)) return false;
            }
            if (!again.Unallocated.OrderBy(id => id).SequenceEqual(saved.Unallocated.OrderBy(id => id))) return false;
            if ((again.LotteryNumbers == null) != (saved.LotteryNumbers == null)) return false;
            return again.LotteryNumbers == null || again.LotteryNumbers.All(pair => saved.LotteryNumbers!.TryGetValue(pair.Key, out int number) && number == pair.Value);
        }
    }
}
