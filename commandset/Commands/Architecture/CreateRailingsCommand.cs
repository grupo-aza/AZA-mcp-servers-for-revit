using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    public sealed class CreateRailingsRequest
    {
        public List<NewRailing> Railings { get; set; }
    }

    public sealed class NewRailing
    {
        public long TypeId { get; set; }

        /// <summary>A stair or ramp, which gets a railing on each side.</summary>
        public long? HostId { get; set; }

        /// <summary>treads or stringer.</summary>
        public string Position { get; set; } = "treads";

        /// <summary>Delete the railings the stair or ramp has.</summary>
        public bool Replace { get; set; }

        public string Level { get; set; }
        public double Offset { get; set; }
        public PointPath Path { get; set; }

        /// <summary>Turn the railing to the other side of its line.</summary>
        public bool Flip { get; set; }
    }

    public class CreateRailingsCommand : ModelCommand<CreateRailingsRequest>
    {
        public override string CommandName => "create_railings";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateRailingsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateRailingsRequest request)
        {
            CheckCount(request.Railings, "railings", 100);
            List<Railing> created = null;
            Change(doc, "Create railings", () => created = ForEach(request.Railings, "Railing", r => Create(doc, r)).SelectMany(r => r).ToList());
            return new
            {
                success = true,
                railings = created.Select(r =>
                {
                    var type = (RailingType)doc.GetElement(r.GetTypeId());
                    return new
                    {
                        id = r.Id.GetValue(),
                        type = type.Name,
                        height = Math.Round(UnitConversion.ToMillimeters(type.TopRailHeight), 1),
                        length = Math.Round(UnitConversion.ToMillimeters(r.GetPath().Sum(c => c.Length)), 1),
                        hostId = r.HasHost ? r.HostId.GetValue() : (long?)null
                    };
                })
            };
        }

        private static List<Railing> Create(Document doc, NewRailing request)
        {
            RailingType type = ModelLookup.Get<RailingType>(doc, request.TypeId, "a railing type");
            if (request.HostId.HasValue == (request.Path != null))
            {
                throw new ArgumentException("Give either hostId, a stair or ramp, or path with level.");
            }

            List<Railing> railings = request.HostId.HasValue ? OnHost(doc, request, type) : new List<Railing> { OnPath(doc, request, type) };
            doc.Regenerate();
            if (request.Flip)
            {
                railings.ForEach(r => r.Flip());
            }

            return railings;
        }

        private static List<Railing> OnHost(Document doc, NewRailing request, RailingType type)
        {
            Element host = ModelLookup.Get<Element>(doc, request.HostId.Value, "an element");
            List<ElementId> existing = new FilteredElementCollector(doc).OfClass(typeof(Railing)).Cast<Railing>()
                .Where(r => r.HasHost && r.HostId == host.Id)
                .Select(r => r.Id)
                .ToList();
            if (existing.Count > 0)
            {
                if (!request.Replace)
                {
                    throw new ArgumentException(
                        $"'{host.Name}' already has the railings {string.Join(", ", existing.Select(id => id.GetValue()))}. Give replace to delete them, or change their type with change_element_type.");
                }

                doc.Delete(existing);
                doc.Regenerate();
            }

            if (!Railing.IsValidHostForNewRailing(doc, host.Id))
            {
                throw new ArgumentException($"'{host.Name}' ({host.Id.GetValue()}) is not a stair or ramp that can have railings.");
            }

            RailingPlacementPosition position = request.Position == "stringer" ? RailingPlacementPosition.Stringer : RailingPlacementPosition.Treads;
            return Railing.Create(doc, host.Id, type.Id, position).Select(id => (Railing)doc.GetElement(id)).ToList();
        }

        private static Railing OnPath(Document doc, NewRailing request, RailingType type)
        {
            Level level = ModelLookup.FindLevel(doc, request.Level ?? throw new ArgumentException("A railing along a path needs level."));
            var path = CurveLoop.Create(PlanLines.Flat(doc, request.Path, level.ProjectElevation).ToList<Curve>());
            Railing railing = Railing.Create(doc, path, type.Id, level.Id);
            railing.get_Parameter(BuiltInParameter.STAIRS_RAILING_HEIGHT_OFFSET).Set(request.Offset / 304.8);
            return railing;
        }
    }
}
