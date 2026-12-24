using Newtonsoft.Json.Linq;

namespace RevitMCPCommandSet.Commands.Schedules
{
    /// <summary>What a schedule can be given when it is created or edited. Whatever is null stays as it is.</summary>
    public class ScheduleContent
    {
        public string Name { get; set; }
        public List<ScheduleColumn> Fields { get; set; }
        public List<string> FieldOrder { get; set; }

        /// <summary>Takes the place of all the filters there are.</summary>
        public List<ScheduleCondition> Filters { get; set; }

        /// <summary>Takes the place of all the sorting there is.</summary>
        public List<ScheduleSort> SortBy { get; set; }

        public bool? Itemized { get; set; }
        public bool? GrandTotal { get; set; }
        public bool? ShowTitle { get; set; }
        public bool? ShowHeaders { get; set; }
        public long? TemplateId { get; set; }
    }

    public sealed class ScheduleColumn
    {
        public string Field { get; set; }
        public string Heading { get; set; }
        public bool? Hidden { get; set; }
        public bool? Total { get; set; }

        /// <summary>In mm on the sheet.</summary>
        public double? Width { get; set; }
    }

    public sealed class ScheduleCondition
    {
        public string Field { get; set; }
        public string Operator { get; set; }
        public JToken Value { get; set; }
    }

    public sealed class ScheduleSort
    {
        public string Field { get; set; }
        public bool Descending { get; set; }
        public bool Header { get; set; }
        public bool Footer { get; set; }
        public bool BlankLine { get; set; }
    }
}
