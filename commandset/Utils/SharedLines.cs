namespace RevitMCPCommandSet.Utils
{
    /// <summary>
    /// Joins straight lines that lie on top of each other. Neighboring rooms have the wall between them twice, often
    /// with different lengths, and Revit warns about boundary lines that overlap.
    /// </summary>
    internal static class SharedLines
    {
        public sealed class Segment
        {
            public double X1 { get; set; }
            public double Y1 { get; set; }
            public double X2 { get; set; }
            public double Y2 { get; set; }
        }

        private sealed class Track
        {
            public double DirX, DirY, Offset;
            public readonly List<(double From, double To)> Parts = new List<(double From, double To)>();
        }

        /// <param name="tolerance">How far apart lines can be and still count as the same.</param>
        public static List<Segment> Merge(IEnumerable<Segment> segments, double tolerance)
        {
            var tracks = new List<Track>();
            foreach (Segment s in segments)
            {
                double length = Math.Sqrt((s.X2 - s.X1) * (s.X2 - s.X1) + (s.Y2 - s.Y1) * (s.Y2 - s.Y1));
                if (length <= tolerance)
                {
                    continue;
                }

                double dirX = (s.X2 - s.X1) / length, dirY = (s.Y2 - s.Y1) / length;

                // Both ways along a line are the same line.
                if (dirX < -1e-9 || (Math.Abs(dirX) <= 1e-9 && dirY < 0))
                {
                    (dirX, dirY) = (-dirX, -dirY);
                }

                Track track = tracks.FirstOrDefault(t => Math.Abs(t.DirX * dirY - t.DirY * dirX) * length <= tolerance
                                                         && Math.Abs(Offset(t, s.X1, s.Y1) - t.Offset) <= tolerance
                                                         && Math.Abs(Offset(t, s.X2, s.Y2) - t.Offset) <= tolerance);
                if (track == null)
                {
                    track = new Track { DirX = dirX, DirY = dirY };
                    track.Offset = Offset(track, s.X1, s.Y1);
                    tracks.Add(track);
                }

                double a = Along(track, s.X1, s.Y1), b = Along(track, s.X2, s.Y2);
                track.Parts.Add((Math.Min(a, b), Math.Max(a, b)));
            }

            var merged = new List<Segment>();
            foreach (Track track in tracks)
            {
                double from = double.NaN, to = double.NaN;
                foreach (var part in track.Parts.OrderBy(p => p.From))
                {
                    if (part.From <= to + tolerance)
                    {
                        to = Math.Max(to, part.To);
                        continue;
                    }

                    Add(merged, track, from, to);
                    (from, to) = part;
                }

                Add(merged, track, from, to);
            }

            return merged;
        }

        private static double Along(Track t, double x, double y) => x * t.DirX + y * t.DirY;

        private static double Offset(Track t, double x, double y) => y * t.DirX - x * t.DirY;

        private static void Add(List<Segment> merged, Track t, double from, double to)
        {
            if (!double.IsNaN(from))
            {
                merged.Add(new Segment
                {
                    X1 = from * t.DirX - t.Offset * t.DirY, Y1 = from * t.DirY + t.Offset * t.DirX,
                    X2 = to * t.DirX - t.Offset * t.DirY, Y2 = to * t.DirY + t.Offset * t.DirX
                });
            }
        }
    }
}
