using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests
{
    public class StackNumberingTests
    {
        private static StackNumbering.Piece Piece(long id, double x, double y, double bottom, double top, string name = null) =>
            new() { Id = id, X = x, Y = y, Bottom = bottom, Top = top, Name = name };

        [Fact]
        public void OneNameForAllFloorsReadingThePlanLikeText()
        {
            List<StackNumbering.Stack> stacks = StackNumbering.Group(new[]
            {
                Piece(1, 5000, 0, 0, 3000), Piece(2, 5030, 10, 3000, 6000),
                Piece(3, 0, 200, 0, 3000),
                Piece(4, 9000, 8000, 0, 3000),
                Piece(5, 2000, 0, 0, 600)
            }, 2000);
            StackNumbering.Name(stacks, "TQ-", 1, false, new[] { "TQ-2" });

            Assert.Equal(new[] { "TQ-1", "TQ-3", "TQ-4" }, stacks.Select(s => s.Name));
            Assert.Equal(new long[] { 4 }, stacks[0].Pieces.Select(p => p.Id));
            Assert.Equal(new long[] { 1, 2 }, stacks[2].Pieces.Select(p => p.Id));
        }

        [Fact]
        public void AlignedStacksAlwaysComeInTheSameOrder()
        {
            StackNumbering.Piece upper = Piece(1, 98084.0000001, 16230, 0, 3000), lower = Piece(2, 98084, 16064, 0, 3000);
            foreach (StackNumbering.Piece[] pieces in new[] { new[] { upper, lower }, new[] { lower, upper } })
            {
                List<StackNumbering.Stack> stacks = StackNumbering.Group(pieces, 2000);
                StackNumbering.Name(stacks, "", 2, false, Array.Empty<string>());
                Assert.Equal(new[] { "1:01", "2:02" }, stacks.Select(s => $"{s.Pieces[0].Id}:{s.Name}"));
            }
        }

        [Fact]
        public void KeepsNamesAndLeavesConflictsToSomeone()
        {
            StackNumbering.Piece[] pieces =
            {
                Piece(1, 0, 0, 0, 3000, "TQ-7"), Piece(2, 0, 0, 3000, 6000),
                Piece(3, 2000, 0, 0, 3000, "TQ-1"), Piece(4, 2000, 0, 3000, 6000, "TQ-8"),
                Piece(5, 4000, 0, 0, 3000)
            };
            List<StackNumbering.Stack> stacks = StackNumbering.Group(pieces, 2000);
            StackNumbering.Name(stacks, "TQ-", 1, false, Array.Empty<string>());
            Assert.Equal(new[] { "TQ-7", null, "TQ-2" }, stacks.Select(s => s.Name));
            Assert.True(stacks[1].IsConflict);

            StackNumbering.Name(stacks, "TQ-", 1, true, Array.Empty<string>());
            Assert.Equal(new[] { "TQ-1", "TQ-2", "TQ-3" }, stacks.Select(s => s.Name));
        }
    }
}
