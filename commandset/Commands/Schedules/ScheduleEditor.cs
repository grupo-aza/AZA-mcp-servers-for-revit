using Autodesk.Revit.DB;
using RevitMCPCommandSet.Commands.Views;
using RevitMCPCommandSet.Services.DataExtraction;
using RevitMCPCommandSet.Services.Parameters;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Schedules
{
    /// <summary>Changes the columns, filters and sorting of a schedule. Runs inside a transaction.</summary>
    internal static class ScheduleEditor
    {
        private const int MaxListed = 80;

        // The name of this field is in Revit's language.
        private const string Count = "count";

        public static void Apply(ViewSchedule schedule, ScheduleContent content)
        {
            Document doc = schedule.Document;
            ScheduleDefinition definition = schedule.Definition;
            if (!string.IsNullOrWhiteSpace(content.Name))
            {
                schedule.Name = content.Name.Trim();
            }

            foreach (ScheduleColumn column in content.Fields ?? new List<ScheduleColumn>())
            {
                Apply(definition, FindOrAdd(doc, definition, column.Field, false), column);
            }

            if (content.FieldOrder?.Count > 0)
            {
                List<ScheduleFieldId> first = content.FieldOrder.Select(n => Existing(definition, n).FieldId).Distinct().ToList();
                definition.SetFieldOrder(first.Concat(definition.GetFieldOrder().Where(id => !first.Contains(id))).ToList());
            }

            if (content.Filters != null)
            {
                definition.ClearFilters();
                foreach (ScheduleCondition condition in content.Filters)
                {
                    ScheduleField field = FindOrAdd(doc, definition, condition.Field, true);
                    try
                    {
                        definition.AddFilter(FilterFor(doc, definition, field, condition));
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                    {
                        throw new ArgumentException(
                            $"Revit doesn't take the filter '{condition.Field} {condition.Operator} {condition.Value}': {ex.Message}");
                    }
                }
            }

            if (content.SortBy != null)
            {
                definition.ClearSortGroupFields();
                foreach (ScheduleSort sort in content.SortBy)
                {
                    definition.AddSortGroupField(new ScheduleSortGroupField(
                        FindOrAdd(doc, definition, sort.Field, true).FieldId,
                        sort.Descending ? ScheduleSortOrder.Descending : ScheduleSortOrder.Ascending)
                    {
                        ShowHeader = sort.Header,
                        ShowFooter = sort.Footer,
                        ShowBlankLine = sort.BlankLine
                    });
                }
            }

            definition.IsItemized = content.Itemized ?? definition.IsItemized;
            definition.ShowTitle = content.ShowTitle ?? definition.ShowTitle;
            definition.ShowHeaders = content.ShowHeaders ?? definition.ShowHeaders;
            definition.ShowGrandTotal = content.GrandTotal ?? definition.ShowGrandTotal;
            if (content.TemplateId.HasValue)
            {
                ViewSettings.ApplyTemplate(doc, schedule, content.TemplateId.Value);
            }
        }

        public static void Remove(ViewSchedule schedule, List<string> fields)
        {
            foreach (string name in fields ?? new List<string>())
            {
                schedule.Definition.RemoveField(Existing(schedule.Definition, name).FieldId);
            }
        }

        public static object Describe(ViewSchedule schedule)
        {
            ScheduleDefinition definition = schedule.Definition;
            ScheduleReader.TryRefresh(schedule);
            return new
            {
                id = schedule.Id.GetValue(),
                name = schedule.Name,
                rows = schedule.GetTableData().GetSectionData(SectionType.Body).NumberOfRows,
                itemized = definition.IsItemized,
                fields = Fields(definition).Select(f => new
                {
                    field = f.GetName(),
                    heading = f.ColumnHeading,
                    hidden = f.IsHidden,
                    total = f.CanTotal() ? f.DisplayType == ScheduleFieldDisplayType.Totals : (bool?)null
                }),
                filters = definition.GetFilters().Select(f => new
                {
                    field = definition.GetField(f.FieldId).GetName(),
                    @operator = f.FilterType.ToString()
                }),
                sortBy = definition.GetSortGroupFields().Select(s => definition.GetField(s.FieldId).GetName())
            };
        }

        private static IEnumerable<ScheduleField> Fields(ScheduleDefinition definition) =>
            definition.GetFieldOrder().Select(definition.GetField);

        private static void Apply(ScheduleDefinition definition, ScheduleField field, ScheduleColumn column)
        {
            field.ColumnHeading = column.Heading ?? field.ColumnHeading;
            field.IsHidden = column.Hidden ?? field.IsHidden;
            if (column.Width.HasValue)
            {
                field.SheetColumnWidth = column.Width.Value / 304.8;
            }

            if (column.Total.HasValue)
            {
                if (column.Total.Value && !field.CanTotal())
                {
                    throw new ArgumentException($"Revit can't add up '{field.GetName()}'.");
                }

                if (field.CanTotal())
                {
                    field.DisplayType = column.Total.Value ? ScheduleFieldDisplayType.Totals : ScheduleFieldDisplayType.Standard;
                }
            }
        }

        private static ScheduleField Existing(ScheduleDefinition definition, string name) =>
            Find(definition, name)
            ?? throw new ArgumentException(
                $"The schedule has no field '{name}'. It has: {string.Join("; ", Fields(definition).Select(f => f.GetName()))}.");

        private static ScheduleField Find(ScheduleDefinition definition, string name)
        {
            string wanted = (name ?? "").Trim();
            return Fields(definition).FirstOrDefault(f => Same(f.GetName(), wanted))
                   ?? Fields(definition).FirstOrDefault(f => Same(f.ColumnHeading, wanted))
                   ?? Fields(definition).FirstOrDefault(f => IsBuiltIn(f.ParameterId, wanted) || (f.FieldType == ScheduleFieldType.Count && wanted == Count));
        }

        /// <param name="hide">For a field that is only needed to filter or sort, when it isn't a column yet.</param>
        private static ScheduleField FindOrAdd(Document doc, ScheduleDefinition definition, string name, bool hide)
        {
            ScheduleField existing = Find(definition, name);
            if (existing != null)
            {
                return existing;
            }

            string wanted = (name ?? "").Trim();
            IList<SchedulableField> all = definition.GetSchedulableFields();
            SchedulableField match = all
                .Where(f => Same(f.GetName(doc), wanted) || IsBuiltIn(f.ParameterId, wanted) || (f.FieldType == ScheduleFieldType.Count && wanted == Count))
                // The element's own parameter before the ones of its room or of the project, which can have the same name.
                .OrderBy(f => f.FieldType == ScheduleFieldType.Instance ? 0 : f.FieldType == ScheduleFieldType.ElementType ? 1 : 2)
                .FirstOrDefault();
            if (match == null)
            {
                List<string> names = all.Select(f => f.GetName(doc)).Distinct().OrderBy(n => n, StringComparer.CurrentCulture).ToList();
                throw new ArgumentException(
                    $"This schedule can't have a field '{name}'. Fields it can have: {string.Join("; ", names.Take(MaxListed))}" +
                    (names.Count > MaxListed ? $"; and {names.Count - MaxListed} more." : "."));
            }

            ScheduleField added = definition.AddField(match);
            added.IsHidden = hide;
            return added;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);

        private static bool IsBuiltIn(ElementId parameterId, string name) =>
            parameterId.GetValue() < 0 && ((BuiltInParameter)parameterId.GetIntValue()).ToString() == name;

        private static ScheduleFilter FilterFor(Document doc, ScheduleDefinition definition, ScheduleField field, ScheduleCondition condition)
        {
            ScheduleFilterType type = TypeOf(condition.Operator);
            if (type == ScheduleFilterType.HasValue || type == ScheduleFilterType.HasNoValue)
            {
                return new ScheduleFilter(field.FieldId, type);
            }

            object value = field.FieldType == ScheduleFieldType.Count
                ? condition.Value.ToObject<int>()
                : FilterValue.Read(doc, new[] { definition.CategoryId }, field.ParameterId, field.GetName(), condition.Value);
            switch (value)
            {
                case string text: return new ScheduleFilter(field.FieldId, type, text);
                case int whole: return new ScheduleFilter(field.FieldId, type, whole);
                case double number: return new ScheduleFilter(field.FieldId, type, number);
                default: return new ScheduleFilter(field.FieldId, type, (ElementId)value);
            }
        }

        private static ScheduleFilterType TypeOf(string name)
        {
            switch (name)
            {
                case "equals": return ScheduleFilterType.Equal;
                case "notEquals": return ScheduleFilterType.NotEqual;
                case "greater": return ScheduleFilterType.GreaterThan;
                case "greaterOrEqual": return ScheduleFilterType.GreaterThanOrEqual;
                case "less": return ScheduleFilterType.LessThan;
                case "lessOrEqual": return ScheduleFilterType.LessThanOrEqual;
                case "contains": return ScheduleFilterType.Contains;
                case "notContains": return ScheduleFilterType.NotContains;
                case "beginsWith": return ScheduleFilterType.BeginsWith;
                case "endsWith": return ScheduleFilterType.EndsWith;
                case "hasValue": return ScheduleFilterType.HasValue;
                case "hasNoValue": return ScheduleFilterType.HasNoValue;
                default: throw new ArgumentException($"'{name}' is not a comparison this tool knows.");
            }
        }
    }
}
