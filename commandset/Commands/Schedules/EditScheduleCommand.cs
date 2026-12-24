using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Schedules
{
    public sealed class EditScheduleRequest : ScheduleContent
    {
        public long ScheduleId { get; set; }
        public List<string> RemoveFields { get; set; }
    }

    public class EditScheduleCommand : ModelCommand<EditScheduleRequest>
    {
        public override string CommandName => "edit_schedule";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public EditScheduleCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, EditScheduleRequest request)
        {
            var schedule = ModelLookup.Get<ViewSchedule>(doc, request.ScheduleId, "a schedule");
            Change(doc, "Edit schedule", () =>
            {
                ScheduleEditor.Remove(schedule, request.RemoveFields);
                ScheduleEditor.Apply(schedule, request);
            });
            return new { success = true, schedule = ScheduleEditor.Describe(schedule) };
        }
    }
}
