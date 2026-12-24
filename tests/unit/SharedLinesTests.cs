using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests;

public class SharedLinesTests
{
    private static List<string> Merge(params (double X1, double Y1, double X2, double Y2)[] lines) => SharedLines
        .Merge(lines.Select(l => new SharedLines.Segment { X1 = l.X1, Y1 = l.Y1, X2 = l.X2, Y2 = l.Y2 }), 0.01)
        .Select(s => FormattableString.Invariant($"{s.X1:0.###},{s.Y1:0.###} {s.X2:0.###},{s.Y2:0.###}"))
        .ToList();

    [Fact]
    public void OverlappingLines_BecomeOne_WhicheverWayTheyRun() =>
        Assert.Equal(["0,2 10,2"], Merge((0, 2, 6, 2), (10, 2, 4, 2), (1, 2, 3, 2)));

    [Fact]
    public void LinesInARow_AreJoined_ButGapsStay() =>
        Assert.Equal(["5,0 5,8", "5,9 5,12"], Merge((5, 4, 5, 0), (5, 4, 5, 8), (5, 12, 5, 9)));

    [Fact]
    public void ParallelAndCrossingLines_StayApart() =>
        Assert.Equal(3, Merge((0, 0, 10, 0), (0, 1, 10, 1), (5, -5, 5, 5)).Count);

    [Fact]
    public void SlantedLines_KeepTheirPlace() => Assert.Equal(["1,2 7,10"], Merge((1, 2, 4, 6), (7, 10, 2.5, 4)));
}
