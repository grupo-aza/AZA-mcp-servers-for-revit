namespace RevitMCPCommandSet.Models.Common
{
    public class ViewElementsResult
    {
        public long ViewId { get; set; }
        public string ViewName { get; set; }
        public int TotalElementsInView { get; set; }
        /// <summary>How many match the request, also when only part of them is in <see cref="Elements"/>.</summary>
        public int FilteredElementCount { get; set; }

        /// <summary>The startIndex that continues the list. Null when this is all of it.</summary>
        public int? NextStart { get; set; }

        public List<ElementInfo> Elements { get; set; } = new List<ElementInfo>();
    }
}
