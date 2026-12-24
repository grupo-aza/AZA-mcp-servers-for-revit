using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Services.Mep;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Mep
{
    public class CreatePipesAndConduitsCommand : RevitCommandBase
    {
        private const int MaxSegments = 200;

        private readonly object _executionLock = new object();

        private CreatePipesAndConduitsEventHandler _handler => (CreatePipesAndConduitsEventHandler)Handler;

        public override string CommandName => "create_pipes_and_conduits";

        protected override ModelAccess GetModelAccess(JObject parameters) => ModelAccess.Changes;

        public CreatePipesAndConduitsCommand(UIApplication uiApp)
            : base(new CreatePipesAndConduitsEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            MepRequest request = parameters?.ToObject<MepRequest>() ?? new MepRequest();
            if (request.Kind != "pipe" && request.Kind != "conduit")
            {
                throw new ArgumentException("kind must be 'pipe' or 'conduit'.");
            }

            if (request.Segments == null || request.Segments.Count == 0 || request.Segments.Count > MaxSegments)
            {
                throw new ArgumentException($"segments must have between 1 and {MaxSegments} items.");
            }

            lock (_executionLock)
            {
                CreatePipesAndConduitsEventHandler handler = _handler;
                handler.Request = request;
                RaiseAndWaitForCompletion(30000);
                return handler.Result;
            }
        }
    }
}
