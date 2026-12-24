using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Services.DataExtraction;

namespace RevitMCPCommandSet.Commands.DataExtraction
{
    public class GetScheduleDataCommand : RevitCommandBase
    {
        private const int MaxRowsLimit = 1000;

        private GetScheduleDataEventHandler _handler => (GetScheduleDataEventHandler)Handler;

        public override string CommandName => "get_schedule_data";

        public GetScheduleDataCommand(UIApplication uiApp)
            : base(new GetScheduleDataEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            GetScheduleDataEventHandler handler = _handler;
            handler.ScheduleId = parameters?["scheduleId"]?.Value<long?>();
            handler.ScheduleName = parameters?["scheduleName"]?.Value<string>();
            handler.StartRow = Math.Max(parameters?["startRow"]?.Value<int?>() ?? 0, 0);
            handler.MaxRows = Math.Min(Math.Max(parameters?["maxRows"]?.Value<int?>() ?? 200, 1), MaxRowsLimit);
            RaiseAndWaitForCompletion(30000);
            return handler.Result;
        }
    }
}
