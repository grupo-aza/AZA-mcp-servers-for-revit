using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests;

public class StairLayoutTests
{
    private static string Runs(string shape, bool left = true) => string.Join(" | ", StairLayout
        .Create(shape, 16, 8, 280, 1200, 1500, 100, left)
        .Select(r => FormattableString.Invariant($"{r.X1:0},{r.Y1:0} {r.X2:0},{r.Y2:0}")));

    [Theory]
    [InlineData("straight", true, "0,0 4200,0")]
    [InlineData("landing", true, "0,0 1960,0 | 3460,0 5420,0")]
    [InlineData("l", true, "0,0 1960,0 | 2560,600 2560,2560")]
    [InlineData("l", false, "0,0 1960,0 | 2560,-600 2560,-2560")]
    [InlineData("u", true, "0,0 1960,0 | 1960,1300 0,1300")]
    public void Shapes(string shape, bool left, string expected) => Assert.Equal(expected, Runs(shape, left));

    [Theory]
    [InlineData(2800, 16, 290)]
    [InlineData(3060, 17, 280)]
    [InlineData(2880, 16, 280)]
    public void ChoosesRisersAndTread_ThatTheRulesAccept(double height, int risers, double tread)
    {
        var limits = new StairLimits();

        Assert.Equal(risers, limits.RisersFor(height));
        Assert.Equal(tread, limits.TreadFor(height / risers));
        Assert.Empty(limits.Check(height / risers, tread, [(1200, height)]));
    }

    [Fact]
    public void Check_NamesEveryProblem()
    {
        List<string> problems = new StairLimits().Check(190, 250, [(1200, 1900), (1000, 3400)]);

        Assert.Equal(4, problems.Count);
        Assert.StartsWith("riser: 190 mm", problems[0]);
        Assert.StartsWith("tread: 250 mm", problems[1]);
        Assert.StartsWith("run 2: 1000 mm wide", problems[2]);
        Assert.StartsWith("run 2: climbs 3400 mm", problems[3]);
    }
}
