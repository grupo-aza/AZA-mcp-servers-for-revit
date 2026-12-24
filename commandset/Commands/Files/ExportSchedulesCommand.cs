using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Services.DataExtraction;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Files
{
    public sealed class ExportSchedulesRequest : ExportRequest
    {
        public List<long> ScheduleIds { get; set; }
    }

    public class ExportSchedulesCommand : ExportCommand<ExportSchedulesRequest>
    {
        public override string CommandName => "export_schedules";

        public ExportSchedulesCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override void Export(Document doc, ExportSchedulesRequest request, ExportFolder folder)
        {
            CheckCount(request.ScheduleIds, "scheduleIds", 200);
            List<ViewSchedule> schedules = request.ScheduleIds.Distinct().Select(id => ModelLookup.Get<ViewSchedule>(doc, id, "a schedule")).ToList();
            List<string> names = NamesFor(schedules);
            folder.CheckFree(names.Select(n => n + ".csv"));
            for (int i = 0; i < schedules.Count; i++)
            {
                ScheduleReader.TryRefresh(schedules[i]);
                File.WriteAllText(Path.Combine(folder.Work, names[i] + ".csv"), Csv.Write(Rows(schedules[i])), Csv.Encoding);
            }
        }

        private static IEnumerable<IEnumerable<string>> Rows(ViewSchedule schedule)
        {
            TableSectionData body = schedule.GetTableData().GetSectionData(SectionType.Body);
            return Enumerable.Range(0, body.NumberOfRows).Select(row =>
                Enumerable.Range(0, body.NumberOfColumns).Select(column => schedule.GetCellText(SectionType.Body, row, column)));
        }
    }
}
