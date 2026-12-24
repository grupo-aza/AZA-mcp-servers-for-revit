using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Services.DataExtraction
{
    public class GetScheduleDataEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        public long? ScheduleId { get; set; }

        public string ScheduleName { get; set; }

        public int StartRow { get; set; }

        public int MaxRows { get; set; }

        public object Result { get; private set; }

        public void Execute(UIApplication app)
        {
            Document doc = app.ActiveUIDocument.Document;
            ViewSchedule schedule = FindSchedule(doc);
            List<ScheduleField> fields = ScheduleReader.VisibleFields(schedule);

            // A schedule nobody has open can hold rows from before the last model changes.
            bool upToDate = TryRefresh(schedule);
            TableSectionData body = schedule.GetTableData().GetSectionData(SectionType.Body);
            int totalRows = body.NumberOfRows;
            int endRow = Math.Min(StartRow + MaxRows, totalRows);

            var rows = new List<List<string>>();
            for (int row = StartRow; row < endRow; row++)
            {
                var cells = new List<string>();
                for (int column = 0; column < body.NumberOfColumns; column++)
                {
                    cells.Add(schedule.GetCellText(SectionType.Body, row, column));
                }

                rows.Add(cells);
            }

            Result = new
            {
                id = schedule.Id.GetValue(),
                name = schedule.Name,
                upToDate,
                columns = fields.Select(f => new
                {
                    heading = f.ColumnHeading,
                    field = f.GetName(),
                    calculated = f.IsCalculatedField
                }).ToList(),
                // Revit's table body starts with the column headings when the schedule shows them.
                firstRowsAreHeadings = schedule.Definition.ShowHeaders,
                totalRows,
                startRow = StartRow,
                returnedRows = rows.Count,
                hasMore = endRow < totalRows,
                rows
            };
        }

        private ViewSchedule FindSchedule(Document doc)
        {
            if (ScheduleId.HasValue)
            {
                return doc.GetElement(ScheduleId.Value.ToRevitElementId()) as ViewSchedule
                    ?? throw new ArgumentException($"{ScheduleId} is not a schedule in this model. Use list_schedules to find its id.");
            }

            if (string.IsNullOrWhiteSpace(ScheduleName))
            {
                throw new ArgumentException("Give scheduleId or scheduleName. Use list_schedules to see the schedules in this model.");
            }

            // Revit keeps view names unique within a type, so at most one schedule has this name.
            List<ViewSchedule> all = ScheduleReader.All(doc);
            return all.FirstOrDefault(s => string.Equals(s.Name, ScheduleName.Trim(), StringComparison.CurrentCultureIgnoreCase))
                ?? throw new ArgumentException(
                    $"No schedule is named '{ScheduleName}'. This model has: {string.Join(", ", all.Take(40).Select(s => $"'{s.Name}'"))}");
        }

        private static bool TryRefresh(ViewSchedule schedule)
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

        public bool WaitForCompletion(int timeoutMilliseconds = 10000) => throw new NotSupportedException();

        public string GetName() => "AZAMCP: read schedule";
    }
}
