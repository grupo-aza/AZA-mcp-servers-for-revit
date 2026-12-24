using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Services.DataExtraction;

namespace RevitMCPCommandSet.Commands.DataExtraction
{
    public class ListSchedulesCommand : RevitCommandBase
    {
        private ListSchedulesEventHandler _handler => (ListSchedulesEventHandler)Handler;

        public override string CommandName => "list_schedules";

        public ListSchedulesCommand(UIApplication uiApp)
            : base(new ListSchedulesEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            _handler.NameFilter = parameters?["nameContains"]?.Value<string>();
            RaiseAndWaitForCompletion(30000);
            return _handler.Result;
        }
    }
}
