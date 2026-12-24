namespace RevitMCPCommandSet.Utils
{
    /// <summary>Finds which rectangles cover each other.</summary>
    internal static class Overlaps
    {
        public sealed class Box
        {
            /// <summary>Boxes with the same owner, such as the values of one dimension, aren't compared.</summary>
            public long Owner { get; set; }

            public double Left { get; set; }
            public double Bottom { get; set; }
            public double Right { get; set; }
            public double Top { get; set; }
        }

        public sealed class Pair
        {
            public Box First { get; set; }
            public Box Second { get; set; }

            /// <summary>Size of the part they share.</summary>
            public double Width { get; set; }

            public double Height { get; set; }
        }

        /// <param name="tolerance">Boxes that share no more than this in one direction only touch.</param>
        /// <returns>The pairs, worst first.</returns>
        public static List<Pair> Find(IEnumerable<Box> boxes, double tolerance)
        {
            var pairs = new List<Pair>();
            var open = new List<Box>();
            foreach (Box box in boxes.OrderBy(b => b.Left))
            {
                open.RemoveAll(o => o.Right <= box.Left);
                foreach (Box other in open.Where(o => o.Owner != box.Owner))
                {
                    double width = Math.Min(box.Right, other.Right) - box.Left;
                    double height = Math.Min(box.Top, other.Top) - Math.Max(box.Bottom, other.Bottom);
                    if (width > tolerance && height > tolerance)
                    {
                        pairs.Add(new Pair { First = other, Second = box, Width = width, Height = height });
                    }
                }

                open.Add(box);
            }

            return pairs.OrderByDescending(p => p.Width * p.Height).ToList();
        }
    }
}
