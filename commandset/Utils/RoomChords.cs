namespace RevitMCPCommandSet.Utils
{
    /// <summary>Finds where to measure a room from wall to wall. Plan geometry only, in any unit.</summary>
    internal static class RoomChords
    {
        private const double Parallel = 1e-4;

        /// <summary>One straight stretch of the room's outline. <see cref="Index"/> tells the caller which wall it is.</summary>
        public sealed class Side
        {
            public int Index { get; set; }
            public double X1 { get; set; }
            public double Y1 { get; set; }
            public double X2 { get; set; }
            public double Y2 { get; set; }
        }

        public sealed class Chord
        {
            public int From { get; set; }
            public int To { get; set; }
            public double X1 { get; set; }
            public double Y1 { get; set; }
            public double X2 { get; set; }
            public double Y2 { get; set; }

            public double Length => Math.Sqrt((X2 - X1) * (X2 - X1) + (Y2 - Y1) * (Y2 - Y1));
        }

        /// <summary>Direction of the longest side, as a unit vector.</summary>
        public static (double X, double Y) MainDirection(IReadOnlyCollection<Side> sides)
        {
            Side longest = sides.OrderByDescending(Length).First();
            double length = Length(longest);
            return ((longest.X2 - longest.X1) / length, (longest.Y2 - longest.Y1) / length);
        }

        /// <summary>
        /// The longest line across the room in a direction, between two sides that face each other squarely. Null when
        /// there is none.
        /// </summary>
        /// <param name="sides">All the straight sides, of the outline and of the holes.</param>
        /// <param name="avoidX">What not to draw over, usually the room's tag.</param>
        /// <param name="clearance">How far from it is far enough.</param>
        public static Chord Longest(IReadOnlyCollection<Side> sides, double dirX, double dirY, double avoidX, double avoidY, double clearance)
        {
            // Along = position on the measuring line, Across = which measuring line.
            double Along(double x, double y) => x * dirX + y * dirY;
            double Across(double x, double y) => y * dirX - x * dirY;

            var turned = sides.Select(s => new
            {
                s.Index,
                A1 = Along(s.X1, s.Y1), C1 = Across(s.X1, s.Y1),
                A2 = Along(s.X2, s.Y2), C2 = Across(s.X2, s.Y2)
            }).ToList();
            List<double> breaks = turned.SelectMany(s => new[] { s.C1, s.C2 }).OrderBy(c => c).ToList();
            double avoid = Across(avoidX, avoidY);

            Chord best = null;
            double bestLength = 0, bestClear = 0, bestCentered = 0;
            for (int i = 1; i < breaks.Count; i++)
            {
                double gap = breaks[i] - breaks[i - 1];
                if (gap <= 1e-9)
                {
                    continue;
                }

                for (int part = 1; part < 6; part++)
                {
                    double at = breaks[i - 1] + gap * part / 6;
                    var hits = turned
                        .Where(s => Math.Min(s.C1, s.C2) < at && Math.Max(s.C1, s.C2) > at)
                        .Select(s => new
                        {
                            s.Index,
                            At = s.A1 + (s.A2 - s.A1) * (at - s.C1) / (s.C2 - s.C1),
                            Square = Math.Abs(s.A2 - s.A1) <= Parallel * Math.Abs(s.C2 - s.C1)
                        })
                        .OrderBy(h => h.At)
                        .ToList();

                    // The line goes in at one side and out at the next.
                    for (int k = 0; k + 1 < hits.Count; k += 2)
                    {
                        if (!hits[k].Square || !hits[k + 1].Square)
                        {
                            continue;
                        }

                        double length = hits[k + 1].At - hits[k].At;
                        double clear = Math.Min(Math.Abs(at - avoid), clearance);
                        double centered = -Math.Abs(part - 3) * gap;
                        double same = 1e-6 * Math.Max(1, length);
                        bool better = length > bestLength + same
                                      || (length > bestLength - same
                                          && (clear > bestClear + same || (clear > bestClear - same && centered > bestCentered + same)));
                        if (best == null || better)
                        {
                            bestLength = length;
                            bestClear = clear;
                            bestCentered = centered;
                            best = new Chord
                            {
                                From = hits[k].Index,
                                To = hits[k + 1].Index,
                                X1 = hits[k].At * dirX - at * dirY,
                                Y1 = hits[k].At * dirY + at * dirX,
                                X2 = hits[k + 1].At * dirX - at * dirY,
                                Y2 = hits[k + 1].At * dirY + at * dirX
                            };
                        }
                    }
                }
            }

            return best;
        }

        private static double Length(Side s) => Math.Sqrt((s.X2 - s.X1) * (s.X2 - s.X1) + (s.Y2 - s.Y1) * (s.Y2 - s.Y1));
    }
}
