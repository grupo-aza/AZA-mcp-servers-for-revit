using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests;

public class OverlapsTests
{
    private static Overlaps.Box Box(long owner, double left, double bottom, double right, double top) =>
        new() { Owner = owner, Left = left, Bottom = bottom, Right = right, Top = top };

    [Fact]
    public void ReportsWhatTheyShare_WorstFirst()
    {
        List<Overlaps.Pair> pairs = Overlaps.Find([Box(1, 0, 0, 10, 4), Box(2, 8, 3, 20, 8), Box(3, 9, 0, 12, 4), Box(4, 30, 0, 40, 4)], 0);

        Assert.Equal([(1, 3), (2, 3), (1, 2)], pairs.Select(p => (Math.Min(p.First.Owner, p.Second.Owner), Math.Max(p.First.Owner, p.Second.Owner))));
        Assert.Equal((1, 4), (pairs[0].Width, pairs[0].Height));
        Assert.Equal((2, 1), (pairs[2].Width, pairs[2].Height));
    }

    [Fact]
    public void TouchingOrOfTheSameOwner_IsNoOverlap()
    {
        Assert.Empty(Overlaps.Find([Box(1, 0, 0, 10, 4), Box(2, 10, 0, 20, 4), Box(3, 0, 3.8, 10, 8)], 0.3));
        Assert.Empty(Overlaps.Find([Box(1, 0, 0, 10, 4), Box(1, 5, 0, 15, 4)], 0));
    }

    [Fact]
    public void OneInsideTheOther_IsFound() =>
        Assert.Single(Overlaps.Find([Box(1, 0, 0, 100, 100), Box(2, 40, 40, 50, 50)], 0));
}
