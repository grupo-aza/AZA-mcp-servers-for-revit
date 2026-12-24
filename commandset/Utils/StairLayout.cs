namespace RevitMCPCommandSet.Utils
{
    /// <summary>What a stair should measure, in mm. The defaults are those of NBR 9050.</summary>
    public sealed class StairLimits
    {
        public double MinRiser { get; set; } = 160;
        public double MaxRiser { get; set; } = 180;
        public double MinTread { get; set; } = 280;
        public double MaxTread { get; set; } = 320;

        /// <summary>Two risers plus one tread.</summary>
        public double MinStep { get; set; } = 630;

        public double MaxStep { get; set; } = 650;
        public double MinWidth { get; set; } = 1200;

        /// <summary>Height a run may climb without a landing.</summary>
        public double MaxRunHeight { get; set; } = 3200;

        /// <summary>What is wrong with a stair, in words. Empty when it is right.</summary>
        public List<string> Check(double riser, double tread, IEnumerable<(double Width, double Height)> runs)
        {
            var problems = new List<string>();
            Range("riser", riser, MinRiser, MaxRiser);
            Range("tread", tread, MinTread, MaxTread);
            Range("2 risers + tread", 2 * riser + tread, MinStep, MaxStep);
            int i = 0;
            foreach ((double width, double height) in runs)
            {
                i++;
                if (width < MinWidth - 0.5)
                {
                    problems.Add($"run {i}: {width:0} mm wide, less than {MinWidth:0}");
                }

                if (height > MaxRunHeight + 0.5)
                {
                    problems.Add($"run {i}: climbs {height:0} mm without a landing, more than {MaxRunHeight:0}");
                }
            }

            return problems;

            void Range(string what, double value, double min, double max)
            {
                if (value < min - 0.05 || value > max + 0.05)
                {
                    problems.Add($"{what}: {value:0.#} mm, outside {min:0}–{max:0}");
                }
            }
        }

        /// <summary>The fewest risers that aren't too high.</summary>
        public int RisersFor(double height) => Math.Max(2, (int)Math.Ceiling(height / MaxRiser - 1e-6));

        /// <summary>The tread that makes the most comfortable step, as far as its own limits allow.</summary>
        public double TreadFor(double riser)
        {
            double tread = Math.Round(((MinStep + MaxStep) / 2 - 2 * riser) / 5) * 5;
            return Math.Min(MaxTread, Math.Max(MinTread, tread));
        }
    }

    /// <summary>Where the runs of a stair go, as seen from above, for one that starts at the origin and climbs along +X.</summary>
    internal static class StairLayout
    {
        /// <summary>The middle line of a run, from its first riser to its last.</summary>
        public sealed class Run
        {
            public double X1 { get; set; }
            public double Y1 { get; set; }
            public double X2 { get; set; }
            public double Y2 { get; set; }
            public int Risers { get; set; }
        }

        /// <param name="shape">straight, landing (two runs in a row), l or u.</param>
        /// <param name="firstRun">Risers up to the landing.</param>
        /// <param name="landing">Length of the landing between two runs in a row. The turns have one as wide as the runs.</param>
        /// <param name="gap">Between the two runs of a u.</param>
        public static List<Run> Create(string shape, int risers, int firstRun, double tread, double width, double landing, double gap, bool left)
        {
            // A run's last riser leads to the landing or the floor, so it has one tread less than risers.
            double Length(int count) => (count - 1) * tread;
            if (shape == "straight")
            {
                return new List<Run> { new Run { X2 = Length(risers), Risers = risers } };
            }

            int second = risers - firstRun;
            if (firstRun < 2 || second < 2)
            {
                throw new ArgumentException($"Each run needs at least 2 risers; of the {risers}, the first run has {firstRun}.");
            }

            double end = Length(firstRun), side = left ? 1 : -1;
            var run = new Run { Risers = second };
            switch (shape)
            {
                case "landing":
                    run.X1 = end + landing;
                    run.X2 = run.X1 + Length(second);
                    break;
                case "l":
                    run.X1 = run.X2 = end + width / 2;
                    run.Y1 = side * width / 2;
                    run.Y2 = run.Y1 + side * Length(second);
                    break;
                case "u":
                    run.X1 = end;
                    run.X2 = end - Length(second);
                    run.Y1 = run.Y2 = side * (width + gap);
                    break;
                default:
                    throw new ArgumentException($"'{shape}' is not a stair shape: use straight, landing, l or u.");
            }

            return new List<Run> { new Run { X2 = end, Risers = firstRun }, run };
        }
    }
}
