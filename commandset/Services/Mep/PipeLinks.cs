using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Services.Mep
{
    /// <summary>Walks a pipe network through its physical connections.</summary>
    internal static class PipeLinks
    {
        /// <summary>The piping connectors of an element that are a single point.</summary>
        public static IEnumerable<Connector> EndsOf(Element element) =>
            MepElements.ConnectorsOf(element).Where(c => c.ConnectorType == ConnectorType.End && c.Domain == Domain.DomainPiping);

        /// <summary>The connector of another element joined to this one, or null.</summary>
        public static Connector Mate(Connector connector) =>
            connector.IsConnected
                ? connector.AllRefs.Cast<Connector>().FirstOrDefault(c =>
                    (c.ConnectorType == ConnectorType.End || c.ConnectorType == ConnectorType.Curve)
                    && c.Owner.Id.GetValue() != connector.Owner.Id.GetValue()
                    && !(c.Owner is PipeInsulation))
                : null;

        public static Connector Get(Document doc, ElementId owner, int connectorId) =>
            MepElements.ConnectorsOf(doc.GetElement(owner)).First(c => c.Id == connectorId);

        public static Connector OtherEnd(Connector end) => EndsOf(end.Owner).First(c => c.Id != end.Id);

        /// <summary>Elbows, tees, valves and the like, which only exist to join pipes.</summary>
        public static bool IsPart(Element element)
        {
            long category = element.Category?.Id.GetValue() ?? 0;
            return element is FamilyInstance
                && (category == (long)BuiltInCategory.OST_PipeFitting || category == (long)BuiltInCategory.OST_PipeAccessory);
        }

        public static double Run(XYZ a, XYZ b) => new XYZ(b.X - a.X, b.Y - a.Y, 0).GetLength();

        public static bool IsVertical(Pipe pipe)
        {
            List<Connector> ends = EndsOf(pipe).ToList();
            return ends.Count == 2 && Run(ends[0].Origin, ends[1].Origin) < 1 / 304.8;
        }

        public static string SystemName(Element element) =>
            element.Document.GetElement(
                element.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId)?.Name;

        /// <summary>The system types with these names or ids.</summary>
        public static List<PipingSystemType> SystemTypes(Document doc, IEnumerable<string> namesOrIds)
        {
            List<PipingSystemType> all = new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>().ToList();
            return namesOrIds.Select(n => ModelLookup.Match(all, n, "piping system type")).ToList();
        }

        public static IEnumerable<Pipe> PipesOf(Document doc, IEnumerable<PipingSystemType> systems)
        {
            var ids = new HashSet<long>(systems.Select(s => s.Id.GetValue()));
            return new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>().Where(p =>
                ids.Contains((p.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId).GetValue()));
        }

        /// <summary>What a connector is physically joined to, on other elements.</summary>
        public static IEnumerable<Connector> MatesOf(Connector connector) =>
            connector.ConnectorType == ConnectorType.Logical || !connector.IsConnected
                ? Enumerable.Empty<Connector>()
                : connector.AllRefs.Cast<Connector>().Where(c =>
                    c.ConnectorType != ConnectorType.Logical && c.Owner.Id.GetValue() != connector.Owner.Id.GetValue()
                    && (c.Owner is MEPCurve || c.Owner is FamilyInstance));
    }
}
