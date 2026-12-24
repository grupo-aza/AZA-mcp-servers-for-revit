namespace RevitMCPCommandSet.Utils
{
    public enum FittingKind
    {
        Elbow,
        Union,
        Transition,
        Tee,
        Cross
    }

    /// <summary>Decides which fitting joins the pipe or conduit ends that meet at one point.</summary>
    /// <remarks>Has no Revit dependencies so it can be tested outside Revit.</remarks>
    public static class PipeJunction
    {
        /// <summary>Below this bend two ends count as one straight run. Revit's elbows start at about 2 degrees.</summary>
        private const double StraightDegrees = 2;

        private const double SameDiameterFeet = 1e-4;

        public sealed class End
        {
            /// <summary>Unit vector pointing out of the pipe at this end.</summary>
            public double X { get; set; }
            public double Y { get; set; }
            public double Z { get; set; }
            public double Diameter { get; set; }
        }

        public sealed class Plan
        {
            public FittingKind Kind { get; set; }

            /// <summary>Indexes of the ends in the order Revit expects: the straight run first, then the branches.</summary>
            public int[] Order { get; set; }
        }

        /// <exception cref="InvalidOperationException">No standard fitting joins these ends.</exception>
        public static Plan Choose(IList<End> ends)
        {
            switch (ends.Count)
            {
                case 2:
                    double bend = BendDegrees(ends[0], ends[1]);
                    if (bend > 180 - StraightDegrees)
                    {
                        throw new InvalidOperationException("Both segments leave this point in the same direction, so they overlap.");
                    }

                    FittingKind kind = bend >= StraightDegrees ? FittingKind.Elbow
                        : Math.Abs(ends[0].Diameter - ends[1].Diameter) <= SameDiameterFeet ? FittingKind.Union
                        : FittingKind.Transition;
                    return new Plan { Kind = kind, Order = new[] { 0, 1 } };

                case 3:
                    int[] run = StraightRun(ends, new[] { 0, 1, 2 })
                        ?? throw new InvalidOperationException("Three segments meet here but no two of them are in line, which a tee needs.");
                    return new Plan { Kind = FittingKind.Tee, Order = run.Concat(new[] { 0, 1, 2 }.Except(run)).ToArray() };

                case 4:
                    int[] all = { 0, 1, 2, 3 };
                    int[] first = StraightRun(ends, all);
                    int[] second = first == null ? null : StraightRun(ends, all.Except(first).ToArray());
                    if (second == null)
                    {
                        throw new InvalidOperationException("Four segments meet here but they don't form two straight runs, which a cross needs.");
                    }

                    return new Plan { Kind = FittingKind.Cross, Order = first.Concat(second).ToArray() };

                default:
                    throw new InvalidOperationException($"{ends.Count} segment ends meet here; fittings join 2, 3 or 4.");
            }
        }

        /// <summary>Whether a pipe end needs a transition to join the connector of a fixture or equipment at the same point.</summary>
        /// <exception cref="InvalidOperationException">The pipe doesn't arrive in line with the connector.</exception>
        public static bool NeedsTransition(End pipe, End device)
        {
            if (BendDegrees(pipe, device) >= StraightDegrees)
            {
                throw new InvalidOperationException(FormattableString.Invariant(
                    $"The segment must leave this connector straight, in the direction ({device.X:0.###}, {device.Y:0.###}, {device.Z:0.###}). Draw a short segment that way first and turn after it."));
            }

            return Math.Abs(pipe.Diameter - device.Diameter) > SameDiameterFeet;
        }

        /// <summary>The two ends that are in line with each other, or null.</summary>
        private static int[] StraightRun(IList<End> ends, int[] candidates)
        {
            int[] best = null;
            double bestBend = StraightDegrees;
            for (int i = 0; i < candidates.Length; i++)
            {
                for (int j = i + 1; j < candidates.Length; j++)
                {
                    double bend = BendDegrees(ends[candidates[i]], ends[candidates[j]]);
                    if (bend < bestBend)
                    {
                        bestBend = bend;
                        best = new[] { candidates[i], candidates[j] };
                    }
                }
            }

            return best;
        }

        /// <summary>How much the flow turns going from one end into the other: 0 is straight on.</summary>
        private static double BendDegrees(End a, End b)
        {
            double cosine = -(a.X * b.X + a.Y * b.Y + a.Z * b.Z);
            return Math.Acos(Math.Max(-1, Math.Min(1, cosine))) * 180 / Math.PI;
        }
    }
}
