using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Services.Mep;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Mep
{
    public class ConnectPipesAndConduitsCommand : RevitCommandBase
    {
        private readonly object _executionLock = new object();

        private ConnectPipesAndConduitsEventHandler _handler => (ConnectPipesAndConduitsEventHandler)Handler;

        public override string CommandName => "connect_pipes_and_conduits";

        protected override ModelAccess GetModelAccess(JObject parameters) => ModelAccess.Changes;

        public ConnectPipesAndConduitsCommand(UIApplication uiApp)
            : base(new ConnectPipesAndConduitsEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            lock (_executionLock)
            {
                ConnectPipesAndConduitsEventHandler handler = _handler;
                handler.ElementIds = parameters?["elementIds"]?.ToObject<List<long>>();
                RaiseAndWaitForCompletion(30000);
                return handler.Result;
            }
        }
    }
}
