using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests;

public class PageTests
{
    private static readonly int[] Seven = [1, 2, 3, 4, 5, 6, 7];

    [Fact]
    public void FollowingNextStart_GivesEveryItemOnce()
    {
        var seen = new List<int>();
        int? start = 0;
        while (start is int from)
        {
            var page = new Page<int>(Seven, from, 3);
            Assert.Equal(7, page.Total);
            seen.AddRange(page.Items);
            start = page.NextStart;
        }

        Assert.Equal(Seven, seen);
    }

    [Theory]
    [InlineData(0, 7)]
    [InlineData(0, 0)]
    [InlineData(4, 3)]
    [InlineData(20, 3)]
    public void LastPart_HasNoNext(int start, int limit) => Assert.Null(new Page<int>(Seven, start, limit).NextStart);

    [Fact]
    public void NegativeStart_IsRefused() => Assert.Throws<ArgumentException>(() => new Page<int>(Seven, -1, 3));
}
