using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    public sealed class CreateOpeningsRequest
    {
        public List<NewOpening> Openings { get; set; }
    }

    public sealed class NewOpening
    {
        /// <summary>The wall, floor, roof or ceiling to cut. Without it, the opening is a shaft.</summary>
        public long? HostId { get; set; }

        /// <summary>Opposite corners of a wall opening.</summary>
        public PointMm From { get; set; }

        public PointMm To { get; set; }

        /// <summary>Outline of any other opening.</summary>
        public List<PointMm> Points { get; set; }

        /// <summary>Cut a sloped roof or floor square to its face instead of straight down.</summary>
        public bool SquareToFace { get; set; }

        public string BottomLevel { get; set; }
        public string TopLevel { get; set; }
        public double BottomOffset { get; set; }
        public double TopOffset { get; set; }
    }

    public class CreateOpeningsCommand : ModelCommand<CreateOpeningsRequest>
    {
        public override string CommandName => "create_openings";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateOpeningsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateOpeningsRequest request)
        {
            CheckCount(request.Openings, "openings", 100);
            List<Opening> created = null;
            Change(doc, "Create openings", () => created = ForEach(request.Openings, "Opening", o => Create(doc, o)));
            return new
            {
                success = true,
                openings = created.Select(o => new { id = o.Id.GetValue(), kind = o.Host == null ? "shaft" : "opening", hostId = o.Host?.Id.GetValue() })
            };
        }

        private static Opening Create(Document doc, NewOpening request)
        {
            if (!request.HostId.HasValue)
            {
                return CreateShaft(doc, request);
            }

            Element host = ModelLookup.Get<Element>(doc, request.HostId.Value, "an element");
            if (host is Wall wall)
            {
                if (request.From == null || request.To == null)
                {
                    throw new ArgumentException("An opening in a wall needs from and to, two opposite corners, with z.");
                }

                XYZ from = request.From.ToXyz();
                XYZ to = request.To.ToXyz();
                if (Math.Abs(from.Z - to.Z) < 0.1 || from.DistanceTo(new XYZ(to.X, to.Y, from.Z)) < 0.1)
                {
                    throw new ArgumentException("The two corners must be more than 30 mm apart along the wall and in height.");
                }

                CheckInside(wall, from);
                CheckInside(wall, to);
                return doc.Create.NewOpening(wall, from, to);
            }

            if (!(host is Floor || host is RoofBase || host is Ceiling))
            {
                throw new ArgumentException($"'{host.Name}' is not a wall, floor, roof or ceiling.");
            }

            BoundingBoxXYZ box = host.get_BoundingBox(null);
            return doc.Create.NewOpening(host, PlanLines.Closed(doc, request.Points, box.Max.Z), request.SquareToFace);
        }

        /// <summary>Revit makes an opening beside the wall without a word, and it cuts nothing.</summary>
        private static void CheckInside(Wall wall, XYZ point)
        {
            BoundingBoxXYZ box = wall.get_BoundingBox(null);
            double margin = wall.Width + 1 / 304.8;
            if (box != null && (point.X < box.Min.X - margin || point.X > box.Max.X + margin
                                || point.Y < box.Min.Y - margin || point.Y > box.Max.Y + margin
                                || point.Z < box.Min.Z - 0.01 || point.Z > box.Max.Z + 0.01))
            {
                PointMm min = PointMm.From(box.Min), max = PointMm.From(box.Max);
                throw new ArgumentException(
                    $"One of the corners is outside the wall, which goes from ({min.X}, {min.Y}, {min.Z}) to ({max.X}, {max.Y}, {max.Z}).");
            }
        }

        private static Opening CreateShaft(Document doc, NewOpening request)
        {
            if (request.BottomLevel == null || request.TopLevel == null)
            {
                throw new ArgumentException("Give hostId to cut an element, or bottomLevel and topLevel for a shaft through every floor between them.");
            }

            Level bottom = ModelLookup.FindLevel(doc, request.BottomLevel);
            Level top = ModelLookup.FindLevel(doc, request.TopLevel);
            if (top.Elevation + request.TopOffset / 304.8 <= bottom.Elevation + request.BottomOffset / 304.8)
            {
                throw new ArgumentException("The shaft's top must be above its bottom.");
            }

            Opening shaft = doc.Create.NewOpening(bottom, top, PlanLines.Closed(doc, request.Points, bottom.ProjectElevation));
            shaft.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET).Set(request.BottomOffset / 304.8);
            shaft.get_Parameter(BuiltInParameter.WALL_TOP_OFFSET).Set(request.TopOffset / 304.8);
            return shaft;
        }
    }
}
