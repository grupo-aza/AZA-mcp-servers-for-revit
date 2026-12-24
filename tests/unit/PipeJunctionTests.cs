using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests
{
    public class PipeJunctionTests
    {
        /// <summary>An end pointing along a direction in degrees on plan, tilted up by a slope.</summary>
        private static PipeJunction.End End(double degrees, double diameter = 0.1, double slope = 0)
        {
            double length = Math.Sqrt(1 + slope * slope);
            double radians = degrees * Math.PI / 180;
            return new PipeJunction.End
            {
                X = Math.Cos(radians) / length,
                Y = Math.Sin(radians) / length,
                Z = slope / length,
                Diameter = diameter
            };
        }

        private static PipeJunction.Plan Choose(params PipeJunction.End[] ends) => PipeJunction.Choose(ends);

        [Theory]
        [InlineData(90)]
        [InlineData(135)]
        [InlineData(170)]
        public void ABendTakesAnElbow(double other) => Assert.Equal(FittingKind.Elbow, Choose(End(0), End(other)).Kind);

        [Fact]
        public void AStraightRunTakesAUnionOrATransition()
        {
            Assert.Equal(FittingKind.Union, Choose(End(0), End(180)).Kind);
            Assert.Equal(FittingKind.Transition, Choose(End(0, 0.1), End(180, 0.2)).Kind);
        }

        [Fact]
        public void ASlopedRunIsStillStraight() =>
            Assert.Equal(FittingKind.Union, Choose(End(0, slope: 0.02), End(180, slope: -0.02)).Kind);

        [Theory]
        [InlineData(0, 90, 180, 1)]
        [InlineData(90, 0, 180, 0)]
        [InlineData(0, 180, 45, 2)]
        public void ATeeGetsItsBranchLast(double a, double b, double c, int branch)
        {
            PipeJunction.Plan plan = Choose(End(a), End(b), End(c));
            Assert.Equal(FittingKind.Tee, plan.Kind);
            Assert.Equal(branch, plan.Order[2]);
            Assert.Equal(new[] { 0, 1, 2 }, plan.Order.OrderBy(i => i));
        }

        [Fact]
        public void ACrossPairsEachRun()
        {
            PipeJunction.Plan plan = Choose(End(0), End(90), End(180), End(270));
            Assert.Equal(FittingKind.Cross, plan.Kind);
            Assert.Equal(new[] { 0, 2, 1, 3 }, plan.Order);
        }

        [Fact]
        public void AFixtureTakesAStraightPipe()
        {
            Assert.False(PipeJunction.NeedsTransition(End(180), End(0)));
            PipeJunction.End thin = End(180);
            thin.Diameter /= 2;
            Assert.True(PipeJunction.NeedsTransition(thin, End(0)));
        }

        [Fact]
        public void AFixtureSaysWhichWayToLeaveIt()
        {
            var error = Assert.Throws<InvalidOperationException>(() => PipeJunction.NeedsTransition(End(90), End(0)));
            Assert.Contains("(1, 0, 0)", error.Message);
        }

        [Fact]
        public void RejectsWhatNoFittingJoins()
        {
            Assert.Throws<InvalidOperationException>(() => Choose(End(0), End(0)));
            Assert.Throws<InvalidOperationException>(() => Choose(End(0), End(90), End(200)));
            Assert.Throws<InvalidOperationException>(() => Choose(End(0), End(180), End(90), End(200)));
            Assert.Throws<InvalidOperationException>(() => Choose(End(0), End(72), End(144), End(216), End(288)));
        }
    }
}
