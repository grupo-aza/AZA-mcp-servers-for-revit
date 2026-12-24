namespace RevitMCPCommandSet.Utils
{
    /// <summary>What counts as enough slope, and where water would be trapped. Lengths in any one unit.</summary>
    /// <remarks>Has no Revit dependencies so it can be tested outside Revit.</remarks>
    public static class PipeSlope
    {
        /// <summary>Slopes are rounded to this, in %, so a pipe drawn at exactly the minimum isn't reported.</summary>
        private const double Tolerance = 0.02;

        public sealed class Minimum
        {
            /// <summary>Largest nominal diameter in mm this applies to; null for all others.</summary>
            public double? UpToDiameter { get; set; }

            /// <summary>In %.</summary>
            public double Slope { get; set; }
        }

        /// <returns>The slope in %, or null for a vertical pipe, which has none.</returns>
        public static double? Of(double run, double rise) => run <= 1e-6 ? (double?)null : Math.Abs(rise) / run * 100;

        public static bool IsBelow(double slope, double minimum) => slope < minimum - Tolerance;

        /// <returns>The minimum for a diameter in mm.</returns>
        public static double MinimumFor(IEnumerable<Minimum> minimums, double diameter)
        {
            // Half a millimetre because Revit keeps diameters in feet.
            Minimum match = minimums
                .Where(m => !m.UpToDiameter.HasValue || diameter <= m.UpToDiameter.Value + 0.5)
                .OrderBy(m => m.UpToDiameter ?? double.MaxValue)
                .FirstOrDefault();
            return match?.Slope ?? throw new ArgumentException(
                $"minSlopes has no slope for a diameter of {diameter:0.#} mm. Add one without upToDiameter for all the others.");
        }

        /// <param name="rises">For each pipe that meets here, how much higher its other end is.</param>
        /// <param name="flat">Differences up to this count as level.</param>
        public static bool TrapsWater(IReadOnlyCollection<double> rises, double flat) => rises.Count >= 2 && rises.All(r => r > flat);
    }
}
