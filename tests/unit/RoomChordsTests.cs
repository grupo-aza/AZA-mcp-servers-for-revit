using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests;

public class RoomChordsTests
{
    /// <summary>Side i goes from point i to the next.</summary>
    private static List<RoomChords.Side> Outline(params (double X, double Y)[] points) => points
        .Select((p, i) => (p, q: points[(i + 1) % points.Length], i))
        .Select(s => new RoomChords.Side { Index = s.i, X1 = s.p.X, Y1 = s.p.Y, X2 = s.q.X, Y2 = s.q.Y })
        .ToList();

    [Fact]
    public void Rectangle_IsMeasuredBetweenFacingWalls_AwayFromTheTag()
    {
        RoomChords.Chord width = RoomChords.Longest(Outline((0, 0), (4000, 0), (4000, 3000), (0, 3000)), 1, 0, 2000, 1500, 600);

        Assert.Equal(4000, width.Length, 3);
        Assert.Equal((3, 1), (width.From, width.To));
        Assert.InRange(Math.Abs(width.Y1 - 1500), 499, 1500);
        Assert.InRange(width.Y1, 100, 2900);
    }

    [Fact]
    public void LShape_IsMeasuredWhereItIsLongest()
    {
        List<RoomChords.Side> sides = Outline((0, 0), (6000, 0), (6000, 2000), (3000, 2000), (3000, 5000), (0, 5000));

        RoomChords.Chord x = RoomChords.Longest(sides, 1, 0, 1000, 1000, 300);
        RoomChords.Chord y = RoomChords.Longest(sides, 0, 1, 1000, 1000, 300);

        Assert.Equal(6000, x.Length, 3);
        Assert.InRange(x.Y1, 0, 2000);
        Assert.Equal(5000, y.Length, 3);
        Assert.InRange(y.X1, 0, 3000);
    }

    [Fact]
    public void AColumn_IsGoneAroundWhenThereIsRoom()
    {
        List<RoomChords.Side> sides = Outline((0, 0), (4000, 0), (4000, 1000), (0, 1000));
        sides.AddRange(Outline((1900, 200), (2100, 200), (2100, 700), (1900, 700)).Select(s => { s.Index += 4; return s; }));

        RoomChords.Chord chord = RoomChords.Longest(sides, 1, 0, 0, 0, 100);

        Assert.Equal(4000, chord.Length, 3);
        Assert.True(chord.Y1 is < 200 or > 700);
    }

    [Fact]
    public void TurnedRoom_UsesItsOwnDirection()
    {
        List<RoomChords.Side> sides = Outline((0, 0), (400, 300), (250, 500), (-150, 200));
        (double x, double y) = RoomChords.MainDirection(sides);

        Assert.Equal(500, RoomChords.Longest(sides, x, y, 0, 0, 1).Length, 3);
        Assert.Equal(250, RoomChords.Longest(sides, -y, x, 0, 0, 1).Length, 3);
    }

    [Fact]
    public void SlantedWalls_GiveNoFalseMeasure() =>
        Assert.Null(RoomChords.Longest(Outline((0, 0), (1000, 0), (500, 900)), 1, 0, 0, 0, 1));
}
