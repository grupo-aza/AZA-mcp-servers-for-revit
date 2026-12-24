using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Services.Mep
{
    /// <summary>Adds fittings between pipes or conduits that are already in the model.</summary>
    public class ConnectPipesAndConduitsEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        public List<long> ElementIds { get; set; }

        public object Result { get; private set; }

        public void Execute(UIApplication app)
        {
            Document doc = app.ActiveUIDocument.Document;
            List<ElementId> ids = MepElements.Require(doc, ElementIds);
            if (ids.Count < 2)
            {
                throw new ArgumentException("Give at least two different pipes or conduits.");
            }

            var joiner = new MepJoiner(doc, ids);
            joiner.Join();
            if (joiner.Junctions.Count == 0)
            {
                throw new InvalidOperationException(
                    "None of these pipes or conduits meet: their open ends must be at the same point (within 1 mm), or one must end on the middle of a pipe. " +
                    (joiner.OpenEnds.Count == 0 ? "They have no open ends." : $"Open ends: {string.Join("; ", joiner.OpenEnds)}"));
            }

            int failed = joiner.Junctions.Count(j => !j.Connected);
            Result = new
            {
                success = failed == 0,
                message = $"Added {joiner.Junctions.Count - failed} of {joiner.Junctions.Count} fitting(s)." +
                    (failed > 0 ? " See 'error' in junctions." : ""),
                junctions = joiner.Junctions,
                segments = joiner.Curves.Select(id => MepElements.Describe(doc, id)).ToList(),
                openEnds = joiner.OpenEnds,
                warnings = joiner.Warnings
            };
        }

        public bool WaitForCompletion(int timeoutMilliseconds = 10000) => throw new NotSupportedException();

        public string GetName() => "AZAMCP: connect pipes and conduits";
    }
}
