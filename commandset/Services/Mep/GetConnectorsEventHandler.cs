using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Services.Mep
{
    /// <summary>Lists where pipes, conduits, ducts and cables can join an element.</summary>
    public class GetConnectorsEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        public List<long> ElementIds { get; set; }

        public object Result { get; private set; }

        public void Execute(UIApplication app)
        {
            Document doc = app.ActiveUIDocument.Document;
            Result = new { elements = ElementIds.Distinct().Select(id => Describe(doc, id)).ToList() };
        }

        private static object Describe(Document doc, long id)
        {
            Element element = doc.GetElement(id.ToRevitElementId());
            if (element == null)
            {
                return new { id, error = "Not in this model." };
            }

            return new
            {
                id,
                name = element.Name,
                category = element.Category?.Name,
                connectors = MepElements.ConnectorsOf(element)
                    .Where(c => c.ConnectorType != ConnectorType.Logical)
                    .Select(Describe)
                    .ToList()
            };
        }

        private static object Describe(Connector connector)
        {
            // The others, such as the top of an electrical panel, take a conduit anywhere, and reading Origin can throw.
            bool isPoint = connector.ConnectorType == ConnectorType.End;
            return new
            {
                kind = Kind(connector.Domain),
                position = isPoint ? PointMm.From(connector.Origin) : null,
                direction = isPoint ? Direction(connector.CoordinateSystem.BasisZ) : null,
                diameter = connector.Shape == ConnectorProfileType.Round
                    ? Math.Round(UnitConversion.ToMillimeters(connector.Radius * 2), 1)
                    : (double?)null,
                shape = connector.Shape.ToString(),
                system = connector.Domain == Domain.DomainPiping ? connector.PipeSystemType.ToString() : null,
                description = string.IsNullOrEmpty(connector.Description) ? null : connector.Description,
                connectedTo = connector.AllRefs
                    .Cast<Connector>()
                    .Where(c => c.ConnectorType != ConnectorType.Logical && c.Owner.Id.GetValue() != connector.Owner.Id.GetValue())
                    .Select(c => c.Owner.Id.GetValue())
                    .ToList(),
                note = isPoint ? null : "Not a single point, so create_pipes_and_conduits can't join it."
            };
        }

        private static object Direction(XYZ v) =>
            new { x = Math.Round(v.X, 4), y = Math.Round(v.Y, 4), z = Math.Round(v.Z, 4) };

        private static string Kind(Domain domain)
        {
            switch (domain)
            {
                case Domain.DomainPiping: return "pipe";
                case Domain.DomainCableTrayConduit: return "conduit or cable tray";
                case Domain.DomainHvac: return "duct";
                case Domain.DomainElectrical: return "electrical circuit";
                default: return "undefined";
            }
        }

        public bool WaitForCompletion(int timeoutMilliseconds = 10000) => throw new NotSupportedException();

        public string GetName() => "AZAMCP: get connectors";
    }
}
