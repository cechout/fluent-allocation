using System;
using System.Collections.Generic;
using System.Linq;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using Xunit;
using static FluentAllocation.Tests.Workbooks;

namespace FluentAllocation.Tests
{
    // the allocation engine:
    // what a run gives over small source workbooks built in memory, under both procedures, with and without free seats
    public class AllocationEngineTests
    {
        // rank by rank unless a test names the procedure;
        // most tests of this class hold for both procedures
        private static (AllocationInput Input, AllocationResult Result) Allocate(
            object?[][] participants,
            object?[][] options,
            int optionsPerParticipant = 1,
            int seed = 1,
            AllocationProcedure procedure = AllocationProcedure.RankByRank,
            bool fillFreeSeats = false,
            int? countedWishes = null)
        {
            using var workbook = Source(participants, options);
            SourceLayout layout = Layout(participants, options);
            AllocationInput input = SourceWorkbookReader.Read(workbook, layout);
            var rules = new AllocationRules
            {
                PriorityCount = layout.PriorityCount,
                OptionsPerParticipant = optionsPerParticipant,
                Procedure = procedure,
                FillFreeSeats = fillFreeSeats,
                CountedWishes = countedWishes
            };

            return (input, AllocationEngine.Allocate(input, rules, new Random(seed)));
        }

        private static string[] OptionsOf(AllocationInput input, AllocationResult result, int participantId)
        {
            Participant participant = input.Participants.Single(candidate => candidate.Id == participantId);
            return result.Assignments[participant].Select(option => option.Name.Text).ToArray();
        }


        [Theory]
        [InlineData(AllocationProcedure.RankByRank)]
        [InlineData(AllocationProcedure.LotteryNumber)]
        public void OnlyTheWishesThatCountTakePart(AllocationProcedure procedure)
        {
            // Art is full, so Ben would get his second wish; with one wish counting he gets nothing
            var (input, result) = Allocate(
                new[] { Row(1, "Ada", 1), Row(2, "Ben", 1, 2) },
                new[] { Row(1, "Art", 1), Row(2, "Music", 1) },
                seed: 3, procedure: procedure, countedWishes: 1);

            Assert.Single(result.Unallocated);
            Assert.DoesNotContain(result.Assignments.Values, options => options.Any(option => option.Name.Text == "Music"));
        }

        [Fact]
        public void TheLotteryExplainsEveryWishAndRepeatsFromItsSeed()
        {
            // Art has one seat for two first wishes: the higher number finds it full and gets Music
            var (input, result) = Allocate(
                new[] { Row(1, "Ada", 1, 2), Row(2, "Ben", 1, 2) },
                new[] { Row(1, "Art", 1), Row(2, "Music", 1) },
                seed: 5, procedure: AllocationProcedure.LotteryNumber);
            var rules = new AllocationRules { PriorityCount = 2, OptionsPerParticipant = 1, Procedure = AllocationProcedure.LotteryNumber };
            Dictionary<int, Option> options = input.Options.ToDictionary(option => option.Id);
            Participant first = result.LotteryNumbers!.Single(pair => pair.Value == 1).Key;
            Participant second = result.LotteryNumbers!.Single(pair => pair.Value == 2).Key;

            Assert.Equal(new[] { "1st Art: granted", "2nd Music: not needed" }, AllocationExplanation.Lines(first, rules, result, options).Select(line => line.Text));
            Assert.Equal(new[] { "1st Art: full", "2nd Music: granted" }, AllocationExplanation.Lines(second, rules, result, options).Select(line => line.Text));

            // the stored result comes back from its seed;
            // not once a capacity changed what the run gives, and not without a seed
            ProjectResult saved = ProjectResult.From(result, 5);
            Assert.NotNull(AllocationExplanation.Reproduce(input, rules, saved));
            var wider = new AllocationInput(input.Participants, [new Option(1, input.Options[0].Name, 2), input.Options[1]], input.AttributeNames);
            Assert.Null(AllocationExplanation.Reproduce(wider, rules, saved));
            Assert.Null(AllocationExplanation.Reproduce(input, rules, saved with { Seed = null }));
        }

        [Fact]
        public void RankByRankExplainsItsDraws()
        {
            var (input, result) = Allocate(
                new[] { Row(1, "Ada", 1, 2), Row(2, "Ben", 1, 2) },
                new[] { Row(1, "Art", 1), Row(2, "Music", 1) },
                seed: 2);
            var rules = new AllocationRules { PriorityCount = 2, OptionsPerParticipant = 1 };
            Dictionary<int, Option> options = input.Options.ToDictionary(option => option.Id);
            string[] lines = [.. input.Participants.Select(participant => string.Join(" | ", AllocationExplanation.Lines(participant, rules, result, options).Select(line => line.Text)))];

            Assert.Contains("1st Art: drawn, 2 for 1 seat | 2nd Music: not needed", lines);
            Assert.Contains("1st Art: not drawn, 2 for 1 seat | 2nd Music: granted", lines);
            Assert.Equal(3, result.Record.Count); // two draw for Art, the one not drawn takes Music
        }

        [Fact]
        public void EveryoneGetsTheirFirstChoiceWhenItFits()
        {
            var (input, result) = Allocate(
                new[] { Row(1, "Ada", 1, 2), Row(2, "Ben", 2, 1), Row(3, "Cy", 1, 2) },
                new[] { Row(1, "Art", 2), Row(2, "Music", 1) });

            Assert.Equal(new[] { "Art" }, OptionsOf(input, result, 1));
            Assert.Equal(new[] { "Music" }, OptionsOf(input, result, 2));
            Assert.Equal(new[] { "Art" }, OptionsOf(input, result, 3));
            Assert.Empty(result.Unallocated);
        }

        [Fact]
        public void AnOversubscribedOptionTakesExactlyItsCapacityAndTheRestMoveOn()
        {
            var (input, result) = Allocate(
                new[] { Row(1, "Ada", 1, 2), Row(2, "Ben", 1, 2), Row(3, "Cy", 1, 2), Row(4, "Di", 1, 2) },
                new[] { Row(1, "Art", 2), Row(2, "Music", 2) });

            Assert.Equal(2, result.Assignments.Values.Count(options => options.Single().Name.Text == "Art"));
            Assert.Equal(2, result.Assignments.Values.Count(options => options.Single().Name.Text == "Music"));
            Assert.Empty(result.Unallocated);
        }

        [Fact]
        public void TheLotteryFollowsTheSeed()
        {
            object?[][] participants = Enumerable.Range(1, 10).Select(id => Row(id, $"P{id}", 1)).ToArray();
            object?[][] options = { Row(1, "Art", 3) };

            var first = Allocate(participants, options, seed: 42);
            var second = Allocate(participants, options, seed: 42);

            int[] Winners((AllocationInput Input, AllocationResult Result) run) =>
                run.Input.Participants.Where(participant => run.Result.Assignments[participant].Count == 1).Select(participant => participant.Id).ToArray();

            Assert.Equal(Winners(first), Winners(second));
            Assert.Equal(3, Winners(first).Length);
        }

        // over enough draws every candidate has to win sometimes and lose sometimes
        [Fact]
        public void TheLotteryCanPickAnyCandidate()
        {
            object?[][] participants = Enumerable.Range(1, 5).Select(id => Row(id, $"P{id}", 1)).ToArray();
            object?[][] options = { Row(1, "Art", 2) };
            var wins = new Dictionary<int, int>();

            for (int seed = 0; seed < 500; seed++)
            {
                var (input, result) = Allocate(participants, options, seed: seed);
                foreach (Participant participant in input.Participants.Where(participant => result.Assignments[participant].Count == 1))
                {
                    wins[participant.Id] = wins.GetValueOrDefault(participant.Id) + 1;
                }
            }

            Assert.Equal(5, wins.Count);
            Assert.All(wins.Values, count => Assert.InRange(count, 120, 280));
        }

        [Fact]
        public void AFullOptionSendsTheParticipantToTheNextPriority()
        {
            var (input, result) = Allocate(
                new[] { Row(1, "Ada", 1, 3), Row(2, "Ben", 3, 2) },
                new[] { Row(1, "Art", 0), Row(2, "Music", 1), Row(3, "Sport", 1) });

            // Ben takes the only Sport seat on priority 1, so Ada finds both of hers full
            Assert.Equal(new[] { "Sport" }, OptionsOf(input, result, 2));
            Assert.Empty(OptionsOf(input, result, 1));
            Assert.Equal(new[] { 1 }, result.Unallocated.Select(participant => participant.Id));
        }

        [Fact]
        public void ThereIsNoFallbackIntoOptionsNobodyChose()
        {
            var (_, result) = Allocate(
                new[] { Row(1, "Ada", 1), Row(2, "Ben", 1) },
                new[] { Row(1, "Art", 1), Row(2, "Music", 10) });

            Assert.Single(result.Unallocated);
        }

        [Fact]
        public void SeveralOptionsPerParticipantComeInPriorityOrder()
        {
            var (input, result) = Allocate(
                new[] { Row(1, "Ada", 3, 1, 2) },
                new[] { Row(1, "Art", 1), Row(2, "Music", 1), Row(3, "Sport", 1) },
                optionsPerParticipant: 2);

            Assert.Equal(new[] { "Sport", "Art" }, OptionsOf(input, result, 1));
        }

        [Fact]
        public void TooFewPrioritiesLeaveAParticipantUnallocatedWithWhatTheyGot()
        {
            var (input, result) = Allocate(
                new[] { Row(1, "Ada", 1) },
                new[] { Row(1, "Art", 1), Row(2, "Music", 1) },
                optionsPerParticipant: 2);

            Assert.Equal(new[] { "Art" }, OptionsOf(input, result, 1));
            Assert.Single(result.Unallocated);
        }

        // version 1 stopped at the id of the last options row, so an unsorted worksheet lost every option above it
        [Fact]
        public void AnUnsortedOptionsSheetIsAllocatedCompletely()
        {
            var (input, result) = Allocate(
                new[] { Row(1, "Ada", 9), Row(2, "Ben", 4) },
                new[] { Row(9, "Art", 1), Row(4, "Music", 1) });

            Assert.Equal(new[] { "Art" }, OptionsOf(input, result, 1));
            Assert.Equal(new[] { "Music" }, OptionsOf(input, result, 2));
        }

        [Fact]
        public void NoOptionsPerParticipantMeansNobodyNeedsAnything()
        {
            var (_, result) = Allocate(new[] { Row(1, "Ada", 1) }, new[] { Row(1, "Art", 1) }, optionsPerParticipant: 0);

            Assert.Empty(result.Assignments.Values.SelectMany(options => options));
            Assert.Empty(result.Unallocated);
        }


        // === lottery number ===

        [Fact]
        public void TheFirstNumberGetsTheirFirstChoice()
        {
            object?[][] participants = Enumerable.Range(1, 6).Select(id => Row(id, $"P{id}", 1, 2)).ToArray();
            object?[][] options = { Row(1, "Art", 1), Row(2, "Music", 5) };

            var (_, result) = Allocate(participants, options, procedure: AllocationProcedure.LotteryNumber);

            Assert.Equal(1, result.Assignments.Values.Count(given => given.Single().Name.Text == "Art"));
            Assert.Equal(5, result.Assignments.Values.Count(given => given.Single().Name.Text == "Music"));
        }

        // rank by rank fills Music with those who put it first, so whoever loses the draw for Art finds it full;
        // with a lottery number the loser of Art still competes for Music on equal terms
        [Theory]
        [InlineData(AllocationProcedure.RankByRank, 0, 0)]
        [InlineData(AllocationProcedure.LotteryNumber, 160, 240)]
        public void LosingAFirstChoiceDoesNotCostTheSecond(AllocationProcedure procedure, int least, int most)
        {
            object?[][] participants =
            {
                Row(1, "Ada", 1, 2), Row(2, "Ben", 1, 2),
                Row(3, "Cy", 2, 3), Row(4, "Di", 2, 3)
            };
            object?[][] options = { Row(1, "Art", 1), Row(2, "Music", 2), Row(3, "Sport", 2) };
            int loserGotMusic = 0;

            for (int seed = 0; seed < 400; seed++)
            {
                var (input, result) = Allocate(participants, options, seed: seed, procedure: procedure);
                Participant loser = input.Participants.Take(2).Single(participant => OptionsOf(input, result, participant.Id) is not ["Art"]);
                if (OptionsOf(input, result, loser.Id) is ["Music"]) loserGotMusic++;
            }

            // with a lottery number the loser misses Music only when they draw the last number: half the runs
            Assert.InRange(loserGotMusic, least, most);
        }

        [Fact]
        public void EveryNumberIsEquallyLikelyToComeFirst()
        {
            object?[][] participants = Enumerable.Range(1, 5).Select(id => Row(id, $"P{id}", 1)).ToArray();
            object?[][] options = { Row(1, "Art", 1) };
            var wins = new Dictionary<int, int>();

            for (int seed = 0; seed < 1000; seed++)
            {
                var (input, result) = Allocate(participants, options, seed: seed, procedure: AllocationProcedure.LotteryNumber);
                int winner = input.Participants.Single(participant => result.Assignments[participant].Count == 1).Id;
                wins[winner] = wins.GetValueOrDefault(winner) + 1;
            }

            Assert.Equal(5, wins.Count);
            Assert.All(wins.Values, count => Assert.InRange(count, 140, 260));
        }

        // round two runs backwards, so the last number of round one picks second first
        [Fact]
        public void SeveralOptionsAreGivenInSnakeRounds()
        {
            object?[][] participants = { Row(1, "Ada", 1, 2, 3), Row(2, "Ben", 1, 2, 3) };
            object?[][] options = { Row(1, "Art", 1), Row(2, "Music", 1), Row(3, "Sport", 2) };

            for (int seed = 0; seed < 20; seed++)
            {
                var (input, result) = Allocate(participants, options, optionsPerParticipant: 2, seed: seed, procedure: AllocationProcedure.LotteryNumber);
                Participant first = input.Participants.Single(participant => OptionsOf(input, result, participant.Id)[0] == "Art");
                Participant second = input.Participants.Single(participant => participant != first);

                Assert.Equal(new[] { "Art", "Sport" }, OptionsOf(input, result, first.Id));
                Assert.Equal(new[] { "Music", "Sport" }, OptionsOf(input, result, second.Id));
            }
        }

        [Fact]
        public void TheLotteryNumberFollowsTheSeed()
        {
            object?[][] participants = Enumerable.Range(1, 10).Select(id => Row(id, $"P{id}", 1, 2)).ToArray();
            object?[][] options = { Row(1, "Art", 3), Row(2, "Music", 3) };

            var first = Allocate(participants, options, seed: 7, procedure: AllocationProcedure.LotteryNumber);
            var second = Allocate(participants, options, seed: 7, procedure: AllocationProcedure.LotteryNumber);

            foreach (Participant participant in first.Input.Participants)
            {
                Assert.Equal(OptionsOf(first.Input, first.Result, participant.Id), OptionsOf(second.Input, second.Result, participant.Id));
            }
        }


        // === free seats ===

        [Theory]
        [InlineData(AllocationProcedure.LotteryNumber)]
        [InlineData(AllocationProcedure.RankByRank)]
        public void FreeSeatsGoToWhoeverIsLeft(AllocationProcedure procedure)
        {
            var (input, result) = Allocate(
                new[] { Row(1, "Ada", 1), Row(2, "Ben", 1) },
                new[] { Row(1, "Art", 1), Row(2, "Music", 10) },
                procedure: procedure,
                fillFreeSeats: true);

            Assert.Empty(result.Unallocated);
            Assert.Equal(new[] { "Art", "Music" }, input.Participants.SelectMany(participant => OptionsOf(input, result, participant.Id)).Order());
        }

        [Fact]
        public void FreeSeatsNeverOverfillAnOptionOrRepeatOne()
        {
            object?[][] participants = Enumerable.Range(1, 8).Select(id => Row(id, $"P{id}", 1)).ToArray();
            object?[][] options = { Row(1, "Art", 1), Row(2, "Music", 2), Row(3, "Sport", 3) };

            for (int seed = 0; seed < 50; seed++)
            {
                var (input, result) = Allocate(participants, options, optionsPerParticipant: 2, seed: seed, procedure: AllocationProcedure.LotteryNumber, fillFreeSeats: true);

                foreach (Option option in input.Options)
                {
                    Assert.Equal(option.Capacity, result.Assignments.Values.Count(given => given.Contains(option)));
                }

                Assert.All(result.Assignments.Values, given => Assert.Equal(given.Distinct(), given));
                Assert.Equal(input.Participants.Where(participant => result.Assignments[participant].Count < 2), result.Unallocated);
            }
        }

        [Fact]
        public void WithoutFreeSeatsTheLeftoversStayUnallocated()
        {
            var (_, result) = Allocate(
                new[] { Row(1, "Ada", 1), Row(2, "Ben", 1) },
                new[] { Row(1, "Art", 1), Row(2, "Music", 10) },
                procedure: AllocationProcedure.LotteryNumber);

            Assert.Single(result.Unallocated);
        }
    }
}
