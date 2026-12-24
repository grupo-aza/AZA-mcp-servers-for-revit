using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Services.DataExtraction
{
    public class ListSchedulesEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        public string NameFilter { get; set; }

        public object Result { get; private set; }

        public void Execute(UIApplication app)
        {
            Document doc = app.ActiveUIDocument.Document;
            var schedules = ScheduleReader.All(doc)
                .Where(s => string.IsNullOrEmpty(NameFilter)
                    || s.Name.IndexOf(NameFilter, StringComparison.CurrentCultureIgnoreCase) >= 0)
                .Select(s => new
                {
                    id = s.Id.GetValue(),
                    name = s.Name,
                    category = CategoryName(doc, s.Definition),
                    itemized = s.Definition.IsItemized,
                    includesLinks = s.Definition.IncludeLinkedFiles,
                    columns = ScheduleReader.VisibleFields(s).Select(f => f.ColumnHeading).ToList()
                })
                .ToList();

            Result = new { count = schedules.Count, schedules };
        }

        /// <summary>Null for multi-category schedules, which have no single category.</summary>
        private static string CategoryName(Document doc, ScheduleDefinition definition) =>
            definition.CategoryId == ElementId.InvalidElementId
                ? null
                : Category.GetCategory(doc, definition.CategoryId)?.Name;

        public bool WaitForCompletion(int timeoutMilliseconds = 10000) => throw new NotSupportedException();

        public string GetName() => "AZAMCP: list schedules";
    }
}
