using Autodesk.Revit.DB;

namespace RevitMCPCommandSet.Services.DataExtraction
{
    internal static class ScheduleReader
    {
        /// <summary>
        /// The project's schedules by name. Leaves out view templates and the revision schedules inside title
        /// blocks, which users never see in the Project Browser's schedule list.
        /// </summary>
        public static List<ViewSchedule> All(Document doc) =>
            new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .Where(s => !s.IsTemplate && !s.IsTitleblockRevisionSchedule)
                .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

        /// <summary>The fields shown as columns, in order. Hidden fields have no column in the table.</summary>
        public static List<ScheduleField> VisibleFields(ViewSchedule schedule)
        {
            ScheduleDefinition definition = schedule.Definition;
            return definition.GetFieldOrder()
                .Select(definition.GetField)
                .Where(f => !f.IsHidden)
                .ToList();
        }

        /// <summary>Brings the rows up to date with the model. False when Revit can't do it right now.</summary>
        public static bool TryRefresh(ViewSchedule schedule)
        {
            try
            {
                return schedule.RefreshData();
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                return false;
            }
        }
    }
}
