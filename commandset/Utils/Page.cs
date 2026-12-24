namespace RevitMCPCommandSet.Utils
{
    /// <summary>Part of a list too long for one reply. The AI asks for the next part with <see cref="NextStart"/>.</summary>
    internal sealed class Page<T>
    {
        public Page(IReadOnlyCollection<T> all, int start, int limit)
        {
            if (start < 0)
            {
                throw new ArgumentException("startIndex can't be negative.");
            }

            Total = all.Count;
            Items = limit > 0 ? all.Skip(start).Take(limit).ToList() : all.Skip(start).ToList();
            NextStart = Items.Count > 0 && start + Items.Count < Total ? start + Items.Count : (int?)null;
        }

        public int Total { get; }

        public List<T> Items { get; }

        /// <summary>Null when this is the last part.</summary>
        public int? NextStart { get; }
    }
}
