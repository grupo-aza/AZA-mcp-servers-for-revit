using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Services.Mep
{
    /// <summary>Joins pipes or conduits that are already in the model to each other and to fixtures and equipment.</summary>
    public class ConnectPipesAndConduitsEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        public List<long> ElementIds { get; set; }

        public object Result { get; private set; }

        public void Execute(UIApplication app)
        {
            Document doc = app.ActiveUIDocument.Document;
            (List<ElementId> curves, List<ElementId> devices) = MepElements.Require(doc, ElementIds);
            if (curves.Count == 0 || curves.Count + devices.Count < 2)
            {
                throw new ArgumentException("Give at least two different elements, one of them a pipe or conduit.");
            }

            var joiner = new MepJoiner(doc, curves, devices);
            joiner.Join();
            if (joiner.Junctions.Count == 0)
            {
                List<PointMm> free = devices
                    .SelectMany(id => MepJoiner.OpenConnectorsOf(doc.GetElement(id)))
                    .Select(c => PointMm.From(c.Origin))
                    .ToList();
                throw new InvalidOperationException(
                    "None of these elements meet: open ends must be at the same point (within 1 mm) as another end or a free connector, or on the middle of a pipe. " +
                    (joiner.OpenEnds.Count == 0 ? "The pipes and conduits have no open ends." : $"Open ends: {string.Join("; ", joiner.OpenEnds)}.") +
                    (devices.Count == 0 ? "" : free.Count == 0 ? " The other elements have no free pipe or conduit connector." : $" Free connectors: {string.Join("; ", free)}."));
            }

            int failed = joiner.Junctions.Count(j => !j.Connected);
            Result = new
            {
                success = failed == 0,
                message = $"Joined {joiner.Junctions.Count - failed} of {joiner.Junctions.Count} point(s)." +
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
