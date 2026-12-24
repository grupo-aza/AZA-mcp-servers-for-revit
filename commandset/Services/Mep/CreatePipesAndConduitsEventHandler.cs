using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Newtonsoft.Json;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Services.Mep
{
    public sealed class MepRequest
    {
        [JsonProperty("kind")]
        public string Kind { get; set; }

        [JsonProperty("typeId")]
        public long? TypeId { get; set; }

        [JsonProperty("typeName")]
        public string TypeName { get; set; }

        [JsonProperty("systemTypeId")]
        public long? SystemTypeId { get; set; }

        [JsonProperty("systemTypeName")]
        public string SystemTypeName { get; set; }

        [JsonProperty("levelId")]
        public long? LevelId { get; set; }

        /// <summary>Nominal diameter in mm for segments that don't set their own.</summary>
        [JsonProperty("diameter")]
        public double? Diameter { get; set; }

        [JsonProperty("segments")]
        public List<MepSegment> Segments { get; set; }

        [JsonProperty("addFittings")]
        public bool AddFittings { get; set; } = true;

        [JsonProperty("connectToIds")]
        public List<long> ConnectToIds { get; set; }
    }

    public sealed class MepSegment
    {
        [JsonProperty("start")]
        public PointMm Start { get; set; }

        [JsonProperty("end")]
        public PointMm End { get; set; }

        [JsonProperty("diameter")]
        public double? Diameter { get; set; }
    }

    /// <summary>
    /// Creates all the segments or none, then adds the fittings where they meet. Fittings that fail are reported
    /// and leave the segments in place.
    /// </summary>
    public class CreatePipesAndConduitsEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        /// <summary>Revit refuses anything shorter than a tenth of an inch.</summary>
        private const double MinLengthMm = 2.6;

        public MepRequest Request { get; set; }

        public object Result { get; private set; }

        public void Execute(UIApplication app)
        {
            Document doc = app.ActiveUIDocument.Document;
            bool isPipe = Request.Kind == "pipe";

            CheckGeometry();
            (List<ElementId> existing, List<ElementId> devices) = MepElements.Require(doc, Request.ConnectToIds);
            Level level = MepCatalog.FindLevel(
                doc, Request.LevelId, Request.Segments.Min(s => Math.Min(s.Start.Z, s.End.Z)) / 304.8);

            PipeType pipeType = null;
            PipingSystemType system = null;
            ConduitType conduitType = null;
            if (isPipe)
            {
                pipeType = MepCatalog.FindType<PipeType>(doc, "pipe type", Request.TypeId, Request.TypeName);
                system = MepCatalog.FindType<PipingSystemType>(doc, "piping system type", Request.SystemTypeId, Request.SystemTypeName);
            }
            else
            {
                conduitType = MepCatalog.FindType<ConduitType>(doc, "conduit type", Request.TypeId, Request.TypeName);
            }

            ElementType type = (ElementType)pipeType ?? conduitType;
            List<double> sizes = isPipe ? MepCatalog.Sizes(doc, pipeType) : MepCatalog.Sizes(doc, conduitType);
            List<double?> diameters = Request.Segments
                .Select(s => s.Diameter ?? Request.Diameter)
                .Select(d => d.HasValue ? MepCatalog.MatchSize(sizes, d.Value, type.Name) : (double?)null)
                .ToList();

            var failures = new FailureCollector();
            var created = new List<ElementId>();
            using (Transaction transaction = failures.Start(doc, "AZAMCP: create pipes and conduits"))
            {
                for (int i = 0; i < Request.Segments.Count; i++)
                {
                    XYZ start = Request.Segments[i].Start.ToFeet();
                    XYZ end = Request.Segments[i].End.ToFeet();
                    MEPCurve curve = isPipe
                        ? (MEPCurve)Pipe.Create(doc, system.Id, pipeType.Id, level.Id, start, end)
                        : Conduit.Create(doc, conduitType.Id, start, end, level.Id);
                    if (diameters[i].HasValue)
                    {
                        curve.get_Parameter(DiameterParameter(isPipe)).Set(diameters[i].Value);
                    }

                    created.Add(curve.Id);
                }

                if (transaction.Commit() != TransactionStatus.Committed)
                {
                    throw new InvalidOperationException(
                        $"Revit rejected the segments, so nothing was created: {string.Join(" ", failures.Errors)}");
                }
            }

            CheckCreated(doc, created, diameters);

            var joiner = new MepJoiner(doc, created.Concat(existing), devices);
            if (Request.AddFittings)
            {
                joiner.Join();
            }

            int failed = joiner.Junctions.Count(j => !j.Connected);
            Result = new
            {
                success = failed == 0,
                message = $"Created {created.Count} {Request.Kind} segment(s) and joined {joiner.Junctions.Count - failed} point(s)." +
                    (failed > 0 ? $" {failed} point(s) failed; the segments there are in the model but not connected. See 'error' in junctions." : ""),
                type = new { id = type.Id.GetValue(), name = type.Name },
                systemType = system == null ? null : new { id = system.Id.GetValue(), name = system.Name },
                level = new { id = level.Id.GetValue(), name = level.Name },
                segments = created.Select(id => MepElements.Describe(doc, id)).ToList(),
                junctions = joiner.Junctions,
                openEnds = joiner.OpenEnds,
                warnings = failures.Warnings.Union(joiner.Warnings).ToList()
            };
        }

        private void CheckGeometry()
        {
            for (int i = 0; i < Request.Segments.Count; i++)
            {
                MepSegment segment = Request.Segments[i];
                if (segment.Start == null || segment.End == null)
                {
                    throw new ArgumentException($"Segment {i + 1} needs start and end.");
                }

                if (UnitConversion.ToMillimeters(segment.Start.ToFeet().DistanceTo(segment.End.ToFeet())) < MinLengthMm)
                {
                    throw new ArgumentException($"Segment {i + 1} is shorter than {MinLengthMm} mm, the least Revit accepts.");
                }
            }
        }

        /// <summary>Throwing here rolls the segments back, so a wrong diameter never stays in the model unnoticed.</summary>
        private static void CheckCreated(Document doc, List<ElementId> created, List<double?> diameters)
        {
            for (int i = 0; i < created.Count; i++)
            {
                if (!(doc.GetElement(created[i]) is MEPCurve curve))
                {
                    throw new InvalidOperationException($"Revit removed segment {i + 1} right after creating it, so nothing was kept.");
                }

                if (diameters[i].HasValue && Math.Abs(curve.Diameter - diameters[i].Value) > 1e-4)
                {
                    throw new InvalidOperationException(
                        $"Segment {i + 1} came out with a diameter of {UnitConversion.ToMillimeters(curve.Diameter):0.#} mm instead of {UnitConversion.ToMillimeters(diameters[i].Value):0.#} mm, so nothing was kept.");
                }
            }
        }

        private static BuiltInParameter DiameterParameter(bool isPipe) =>
            isPipe ? BuiltInParameter.RBS_PIPE_DIAMETER_PARAM : BuiltInParameter.RBS_CONDUIT_DIAMETER_PARAM;

        public bool WaitForCompletion(int timeoutMilliseconds = 10000) => throw new NotSupportedException();

        public string GetName() => "AZAMCP: create pipes and conduits";
    }

    internal static class MepElements
    {
        /// <summary>Separates pipes and conduits from fixtures and equipment, and refuses anything else.</summary>
        public static (List<ElementId> Curves, List<ElementId> Devices) Require(Document doc, IEnumerable<long> ids)
        {
            var curves = new List<ElementId>();
            var devices = new List<ElementId>();
            var wrong = new List<long>();
            foreach (long id in (ids ?? Enumerable.Empty<long>()).Distinct())
            {
                Element element = doc.GetElement(id.ToRevitElementId());
                if (element is Pipe || element is Conduit)
                {
                    curves.Add(element.Id);
                }
                else if (element is FamilyInstance && ConnectorsOf(element).Any())
                {
                    devices.Add(element.Id);
                }
                else
                {
                    wrong.Add(id);
                }
            }

            if (wrong.Count > 0)
            {
                throw new ArgumentException(
                    $"These ids are not pipes, conduits, or families with connectors in this model: {string.Join(", ", wrong)}");
            }

            return (curves, devices);
        }

        public static IEnumerable<Connector> ConnectorsOf(Element element)
        {
            ConnectorManager manager = element is MEPCurve curve ? curve.ConnectorManager
                : (element as FamilyInstance)?.MEPModel?.ConnectorManager;
            return manager?.Connectors.Cast<Connector>() ?? Enumerable.Empty<Connector>();
        }

        /// <summary>The segment as it is in the model now; fittings shorten the segments they join.</summary>
        public static object Describe(Document doc, ElementId id)
        {
            var curve = (MEPCurve)doc.GetElement(id);
            Curve line = ((LocationCurve)curve.Location).Curve;
            return new
            {
                id = id.GetValue(),
                diameter = Math.Round(UnitConversion.ToMillimeters(curve.Diameter), 1),
                start = PointMm.From(line.GetEndPoint(0)),
                end = PointMm.From(line.GetEndPoint(1)),
                length = Math.Round(UnitConversion.ToMillimeters(line.Length), 1)
            };
        }
    }
}
