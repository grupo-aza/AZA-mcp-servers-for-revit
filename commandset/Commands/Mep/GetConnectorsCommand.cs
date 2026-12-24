using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Services.Mep;

namespace RevitMCPCommandSet.Commands.Mep
{
    public class GetConnectorsCommand : RevitCommandBase
    {
        private const int MaxElements = 100;

        private readonly object _executionLock = new object();

        private GetConnectorsEventHandler _handler => (GetConnectorsEventHandler)Handler;

        public override string CommandName => "get_connectors";

        public GetConnectorsCommand(UIApplication uiApp)
            : base(new GetConnectorsEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            List<long> ids = parameters?["elementIds"]?.ToObject<List<long>>();
            if (ids == null || ids.Count == 0 || ids.Count > MaxElements)
            {
                throw new ArgumentException($"elementIds must have between 1 and {MaxElements} items.");
            }

            lock (_executionLock)
            {
                GetConnectorsEventHandler handler = _handler;
                handler.ElementIds = ids;
                RaiseAndWaitForCompletion(15000);
                return handler.Result;
            }
        }
    }
}
