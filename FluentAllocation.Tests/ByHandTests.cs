using System;
using System.Collections.Generic;
using System.Linq;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using Xunit;
using static FluentAllocation.Tests.Workbooks;

namespace FluentAllocation.Tests
{
    // options set by hand over a result, and a new run that keeps them
    public class ByHandTests
    {
        private static AllocationInput Input(object?[][] participants, object?[][] options)
        {
            using var workbook = Source(participants, options);
            return SourceWorkbookReader.Read(workbook, Layout(participants, options));
        }

        private static readonly AllocationRules Rules = new() { PriorityCount = 2, OptionsPerParticipant = 1, Procedure = AllocationProcedure.LotteryNumber };

        [Fact]
        public void AnOptionSetByHandReplacesTheDrawnOneAndCanBeReset()
        {
            AllocationInput input = Input(
                new[] { Row(1, "Ada", 1, 2), Row(2, "Ben", 2, 1) },
                new[] { Row(1, "Art", 1), Row(2, "Music", 1) });
            ProjectResult saved = ProjectResult.From(AllocationEngine.Allocate(input, Rules, new Random(3)), 3);
            Assert.Equal(new[] { 1 }, saved.Current(1));

            // Ada moved to Music: Music now holds two, and Ada counts as changed by hand
            ProjectResult moved = saved.WithHand(new Dictionary<int, IReadOnlyList<int>> { [1] = [2] });
            Assert.Equal(new[] { 2 }, moved.Current(1));
            Assert.Equal(new[] { 2 }, moved.SetByHand(1));
            Assert.Empty(moved.SetByHand(2));
            Assert.Equal(new[] { 1 }, moved.HandSet().Keys);
            AllocationResult shown = moved.For(input, 1);
            Assert.Equal(2, shown.Assignments.Values.Count(given => given.Any(option => option.Id == 2)));

            // moved back to what the run gave, or reset, the mark is gone
            Assert.Empty(moved.WithHand(new Dictionary<int, IReadOnlyList<int>> { [1] = [1] }).ByHand);
            Assert.Empty(moved.WithoutHand([1]).ByHand);
        }

        [Fact]
        public void ARunKeepsTheOptionsSetByHandAndDrawsTheOthersAroundThem()
        {
            // two want Art with its one seat; Ada is set to Art by hand, so Ben never gets it, whatever the seed
            AllocationInput input = Input(
                new[] { Row(1, "Ada", 1, 2), Row(2, "Ben", 1, 2) },
                new[] { Row(1, "Art", 1), Row(2, "Music", 1) });
            var pinned = new Dictionary<int, IReadOnlyList<int>> { [1] = [1] };

            for (int seed = 0; seed < 20; seed++)
            {
                AllocationResult result = AllocationEngine.Allocate(input, Rules, new Random(seed), pinned);
                Assert.Equal("Art", result.Assignments[input.Participants[0]].Single().Name.Text);
                Assert.Equal("Music", result.Assignments[input.Participants[1]].Single().Name.Text);
                Assert.Equal(2, result.LotteryNumbers!.Count);

                // the kept options still count as set by hand, and the run comes back from its seed with them
                ProjectResult saved = ProjectResult.From(result, seed, pinned);
                Assert.Equal(new[] { 1 }, saved.SetByHand(1));
                Assert.NotNull(AllocationExplanation.Reproduce(input, Rules, saved));
            }
        }

        [Fact]
        public void ASeatSetByHandPastTheCapacityTakesNobodyElse()
        {
            AllocationInput input = Input(
                new[] { Row(1, "Ada", 2), Row(2, "Ben", 1, 2), Row(3, "Cem", 1) },
                new[] { Row(1, "Art", 1), Row(2, "Music", 1) });
            var pinned = new Dictionary<int, IReadOnlyList<int>> { [1] = [1], [3] = [1] };

            AllocationResult result = AllocationEngine.Allocate(input, Rules, new Random(1), pinned);

            Assert.Equal("Music", result.Assignments[input.Participants[1]].Single().Name.Text);
            Assert.Empty(result.Unallocated);
        }
    }
}
