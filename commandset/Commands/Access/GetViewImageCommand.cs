using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Services;

namespace RevitMCPCommandSet.Commands.Access
{
    public class GetViewImageCommand : RevitCommandBase
    {
        private const int DefaultPixels = 1568;

        private readonly object _executionLock = new object();

        private GetViewImageEventHandler _handler => (GetViewImageEventHandler)Handler;

        public override string CommandName => "get_view_image";

        public GetViewImageCommand(UIApplication uiApp)
            : base(new GetViewImageEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            lock (_executionLock)
            {
                GetViewImageEventHandler handler = _handler;
                handler.ViewId = parameters?["viewId"]?.Value<long?>();
                handler.ViewName = parameters?["viewName"]?.Value<string>();
                handler.ElementIds = parameters?["elementIds"]?.ToObject<List<long>>() ?? new List<long>();
                handler.OnlyVisibleArea = parameters?["onlyVisibleArea"]?.Value<bool?>() == true;
                handler.Pixels = Math.Min(Math.Max(parameters?["pixels"]?.Value<int?>() ?? DefaultPixels, 256), 3000);
                RaiseAndWaitForCompletion(30000);
                return handler.Result;
            }
        }
    }
}
