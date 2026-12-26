using System;
using System.IO;
using System.Linq;
using FluentAllocation.Engines;
using FluentAllocation.Models;
using Xunit;

namespace FluentAllocation.Tests
{
    // the two workbooks in Samples/, run through with many seeds against what has to hold for any lottery
    public class SampleWorkbookTests
    {
        public static TheoryData<string, int, int, int, int, int, AllocationProcedure> Samples => new()
        {
            // file, participants, options, attributes, priorities, options per participant, procedure
            { "employees-and-vacation-weeks.xlsx", 40, 8, 1, 4, 2, AllocationProcedure.LotteryNumber },
            { "employees-and-vacation-weeks.xlsx", 40, 8, 1, 4, 2, AllocationProcedure.RankByRank },
            { "students-and-courses.xlsx", 60, 8, 1, 4, 2, AllocationProcedure.LotteryNumber },
            { "students-and-courses.xlsx", 60, 8, 1, 4, 2, AllocationProcedure.RankByRank }
        };

        [Theory]
        [MemberData(nameof(Samples))]
        public void EveryRunKeepsTheRules(string file, int participants, int options, int attributes, int priorities, int perParticipant, AllocationProcedure procedure)
        {
            using var workbook = SourceWorkbookReader.Open(Path.Combine(AppContext.BaseDirectory, "Samples", file));
            SourceLayout layout = SourceWorkbookReader.Detect(workbook, attributes);
            AllocationInput input = SourceWorkbookReader.Read(workbook, layout);

            // the layout is found in the data, as the import finds it
            Assert.Equal((participants, options, priorities), (layout.ParticipantCount, layout.OptionCount, layout.PriorityCount));

            for (int seed = 0; seed < 50; seed++)
            {
                var rules = new AllocationRules { PriorityCount = priorities, OptionsPerParticipant = perParticipant, Procedure = procedure };
                AllocationResult result = AllocationEngine.Allocate(input, rules, new Random(seed));

                // no option over its capacity
                foreach (Option option in input.Options)
                {
                    Assert.True(result.Assignments.Values.Count(given => given.Contains(option)) <= option.Capacity);
                }

                foreach (Participant participant in input.Participants)
                {
                    int[] given = result.Assignments[participant].Select(option => option.Id).ToArray();

                    // only what was chosen, never twice, in priority order, never more than needed
                    Assert.All(given, id => Assert.Contains(id, participant.Priorities));
                    Assert.Equal(given.Distinct(), given);
                    Assert.Equal(participant.Priorities.Where(given.Contains), given);
                    Assert.True(given.Length <= perParticipant);
                    Assert.Equal(given.Length < perParticipant, result.Unallocated.Contains(participant));
                }
            }
        }
    }
}
