using System.Globalization;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>Groups vertical pipes into stacks and names them, such as TQ-01 and TQ-02. Lengths in mm.</summary>
    /// <remarks>Has no Revit dependencies so it can be tested outside Revit.</remarks>
    public static class StackNumbering
    {
        /// <summary>Pieces of one stack rarely line up exactly from floor to floor.</summary>
        private const double SameAxis = 50;

        /// <summary>Stacks within this distance up or down the plan count as one row, read from left to right.</summary>
        private const double Row = 1000;

        public sealed class Piece
        {
            public long Id { get; set; }
            public double X { get; set; }
            public double Y { get; set; }
            public double Bottom { get; set; }
            public double Top { get; set; }
            public string Name { get; set; }
        }

        public sealed class Stack
        {
            public List<Piece> Pieces { get; set; }
            public string Name { get; set; }

            /// <summary>Names its pieces already had. More than one means someone has to decide.</summary>
            public List<string> OldNames { get; set; }
            public bool IsConflict => OldNames.Count > 1;
            public double Bottom => Pieces.Min(p => p.Bottom);
            public double Top => Pieces.Max(p => p.Top);
        }

        /// <summary>Stacks at least this tall, in the order they are numbered.</summary>
        public static List<Stack> Group(IEnumerable<Piece> pieces, double minHeight)
        {
            var stacks = new List<List<Piece>>();
            foreach (Piece piece in pieces.OrderBy(p => p.Bottom))
            {
                List<List<Piece>> near = stacks.Where(s => s.Any(p => IsSameAxis(p, piece))).ToList();
                var merged = near.SelectMany(s => s).Append(piece).ToList();
                stacks.RemoveAll(near.Contains);
                stacks.Add(merged);
            }

            return stacks
                .Select(s => new Stack
                {
                    Pieces = s,
                    OldNames = s.Select(p => (p.Name ?? "").Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                })
                .Where(s => s.Top - s.Bottom >= minHeight)
                .OrderByDescending(s => Math.Round(s.Pieces[0].Y / Row))
                .ThenBy(s => Math.Round(s.Pieces[0].X))
                .ThenByDescending(s => s.Pieces[0].Y)
                .ToList();
        }

        /// <summary>
        /// Keeps the names stacks already have, unless told to start over, and gives the others the free numbers.
        /// Stacks whose pieces have different names are left without one.
        /// </summary>
        /// <param name="digits">Smallest number of digits: 2 gives TQ-01.</param>
        /// <param name="taken">Names that can't be used again.</param>
        public static void Name(List<Stack> stacks, string prefix, int digits, bool startOver, IEnumerable<string> taken)
        {
            var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
            if (!startOver)
            {
                foreach (Stack stack in stacks)
                {
                    used.UnionWith(stack.OldNames);
                    stack.Name = stack.OldNames.Count == 1 ? stack.OldNames[0] : null;
                }
            }

            int number = 1;
            foreach (Stack stack in stacks.Where(s => startOver || s.OldNames.Count == 0))
            {
                string name;
                do
                {
                    name = prefix + (number++).ToString("D" + digits, CultureInfo.InvariantCulture);
                }
                while (!used.Add(name));

                stack.Name = name;
            }
        }

        private static bool IsSameAxis(Piece a, Piece b) =>
            Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)) <= SameAxis;
    }
}
