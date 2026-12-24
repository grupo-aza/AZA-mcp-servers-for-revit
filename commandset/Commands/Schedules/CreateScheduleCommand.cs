using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Schedules
{
    public sealed class CreateScheduleRequest : ScheduleContent
    {
        public string Kind { get; set; }
        public string Category { get; set; }

        /// <summary>Only for the category of areas.</summary>
        public string AreaScheme { get; set; }
    }

    public class CreateScheduleCommand : ModelCommand<CreateScheduleRequest>
    {
        public override string CommandName => "create_schedule";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateScheduleCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateScheduleRequest request)
        {
            CheckCount(request.Fields, "fields", 100);
            ViewSchedule schedule = null;
            Change(doc, "Create schedule", () =>
            {
                schedule = Create(doc, request);
                ScheduleEditor.Apply(schedule, request);
            });
            return new { success = true, schedule = ScheduleEditor.Describe(schedule) };
        }

        private static ViewSchedule Create(Document doc, CreateScheduleRequest request)
        {
            switch (request.Kind)
            {
                case "sheetList": return ViewSchedule.CreateSheetList(doc);
                case "viewList": return ViewSchedule.CreateViewList(doc);
            }

            Category category = ModelLookup.FindCategory(
                doc, request.Category ?? throw new ArgumentException("A schedule needs the category it lists."));
            if (request.Kind == "materialTakeoff")
            {
                return ViewSchedule.IsValidCategoryForMaterialTakeoff(category.Id)
                    ? ViewSchedule.CreateMaterialTakeoff(doc, category.Id)
                    : throw new ArgumentException($"Revit has no material takeoff for '{category.Name}'.");
            }

            if (!ViewSchedule.IsValidCategoryForSchedule(category.Id))
            {
                throw new ArgumentException($"Revit has no schedule for '{category.Name}'.");
            }

            if (category.Id.GetIntValue() != (int)BuiltInCategory.OST_Areas)
            {
                return ViewSchedule.CreateSchedule(doc, category.Id);
            }

            List<AreaScheme> schemes = new FilteredElementCollector(doc).OfClass(typeof(AreaScheme)).Cast<AreaScheme>().ToList();
            return ViewSchedule.CreateSchedule(doc, category.Id, ModelLookup.Match(schemes, request.AreaScheme, "area scheme").Id);
        }
    }
}
