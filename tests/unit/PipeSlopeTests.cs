using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests
{
    public class PipeSlopeTests
    {
        private static readonly PipeSlope.Minimum[] Minimums =
        {
            new() { Slope = 1 },
            new() { UpToDiameter = 75, Slope = 2 }
        };

        [Theory]
        [InlineData(50, 2)]
        [InlineData(75.0001, 2)]
        [InlineData(100, 1)]
        public void PicksTheMinimumOfTheDiameter(double diameter, double expected)
        {
            Assert.Equal(expected, PipeSlope.MinimumFor(Minimums, diameter));
        }

        [Fact]
        public void SaysWhenADiameterHasNoMinimum()
        {
            Assert.Throws<ArgumentException>(() => PipeSlope.MinimumFor(new[] { Minimums[1] }, 100));
        }

        [Fact]
        public void MeasuresSlopeInEitherDirection()
        {
            Assert.Equal(2, PipeSlope.Of(1000, -20));
            Assert.Null(PipeSlope.Of(0, 3000));
            Assert.False(PipeSlope.IsBelow(1.99, 2));
            Assert.True(PipeSlope.IsBelow(1.9, 2));
        }

        [Fact]
        public void WaterIsTrappedOnlyWhereNothingLeaves()
        {
            Assert.True(PipeSlope.TrapsWater(new[] { 20.0, 30.0 }, 0.5));
            Assert.False(PipeSlope.TrapsWater(new[] { 20.0, -3000.0 }, 0.5));
            Assert.False(PipeSlope.TrapsWater(new[] { 20.0, 0.0 }, 0.5));
            Assert.False(PipeSlope.TrapsWater(new[] { 20.0 }, 0.5));
        }
    }
}
