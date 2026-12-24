using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.AnnotationComponents
{
    public sealed class DimensionRoomsRequest
    {
        public long? ViewId { get; set; }

        /// <summary>Without any, all rooms the view shows.</summary>
        public List<long> RoomIds { get; set; }

        public long? DimensionTypeId { get; set; }
    }

    /// <summary>Puts the clear width and length inside each room of a plan.</summary>
    public class DimensionRoomsCommand : ModelCommand<DimensionRoomsRequest>
    {
        private const double Millimeter = 1 / 304.8;

        // Space for the room's tag, in mm on paper.
        private const double TagClearance = 12;

        public override string CommandName => "dimension_rooms";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public DimensionRoomsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, DimensionRoomsRequest request)
        {
            if (!(ModelLookup.ViewOrOpen(app, doc, request.ViewId) is ViewPlan view))
            {
                throw new ArgumentException("Rooms are dimensioned in plans. Give the viewId of one.");
            }

            List<Room> shown = new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_Rooms)
                .OfType<Room>()
                .Where(r => r.Area > 0)
                .ToList();
            List<Room> rooms = request.RoomIds?.Count > 0
                ? request.RoomIds.Distinct().Select(id => shown.FirstOrDefault(r => r.Id.GetValue() == id)
                    ?? throw new ArgumentException($"'{view.Name}' shows no placed room {id}.")).ToList()
                : shown;
            CheckCount(rooms, "rooms", 300);

            DimensionType type = null;
            if (request.DimensionTypeId.HasValue)
            {
                type = ModelLookup.Get<DimensionType>(doc, request.DimensionTypeId.Value, "a dimension type");
                if (type.StyleType != DimensionStyleType.Linear)
                {
                    throw new ArgumentException($"'{type.Name}' is not a linear dimension type.");
                }
            }

            ILookup<ElementId, RoomTag> tags = new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_RoomTags)
                .OfType<RoomTag>()
                .Where(t => t.Room != null)
                .ToLookup(t => t.Room.Id);
            var results = new List<object>();
            int count = 0;
            Change(doc, "Dimension rooms", () =>
            {
                foreach (Room room in rooms)
                {
                    List<Measure> measures = Dimension(doc, view, room, tags[room.Id].FirstOrDefault(), type);
                    count += measures.Count(m => m.Id != null);
                    results.Add(new
                    {
                        roomId = room.Id.GetValue(),
                        number = room.Number,
                        name = room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString(),
                        dimensions = measures.Where(m => m.Id != null).Select(m => new { id = m.Id.GetValue(), length = m.Length }).ToList(),
                        skipped = measures.Where(m => m.Id == null).Select(m => m.Reason).ToList()
                    });
                }
            });
            return new { success = true, view = new { id = view.Id.GetValue(), name = view.Name }, created = count, rooms = results };
        }

        private sealed class Measure
        {
            public ElementId Id { get; set; }

            /// <summary>In mm.</summary>
            public double Length { get; set; }

            public string Reason { get; set; }
        }

        private static List<Measure> Dimension(Document doc, ViewPlan view, Room room, RoomTag tag, DimensionType type)
        {
            // The inside faces of the finished walls, whatever the project computes areas from.
            List<BoundarySegment> segments = room
                .GetBoundarySegments(new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish })
                .SelectMany(loop => loop)
                .ToList();
            List<RoomChords.Side> sides = segments
                .Select((segment, i) => new { Line = segment.GetCurve() as Line, i })
                .Where(s => s.Line != null)
                .Select(s =>
                {
                    XYZ a = s.Line.GetEndPoint(0), b = s.Line.GetEndPoint(1);
                    return new RoomChords.Side { Index = s.i, X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y };
                })
                .ToList();
            if (sides.Count < 2)
            {
                return new List<Measure> { new Measure { Reason = "It has no straight walls facing each other." } };
            }

            // The first is the one closest to the sheet's horizontal.
            (double x, double y) = RoomChords.MainDirection(sides);
            if (Math.Abs(new XYZ(x, y, 0).DotProduct(view.RightDirection)) < Math.Sqrt(0.5))
            {
                (x, y) = (-y, x);
            }

            XYZ avoid = tag?.TagHeadPosition ?? ((LocationPoint)room.Location).Point;
            double clearance = TagClearance * Millimeter * view.Scale;
            return new[] { new XYZ(x, y, 0), new XYZ(-y, x, 0) }.Select(direction =>
            {
                RoomChords.Chord chord = RoomChords.Longest(sides, direction.X, direction.Y, avoid.X, avoid.Y, clearance);
                return chord == null
                    ? new Measure { Reason = "In one direction, it has no two walls that face each other squarely." }
                    : Create(doc, view, room, segments, chord, type);
            }).ToList();
        }

        private static Measure Create(
            Document doc, ViewPlan view, Room room, List<BoundarySegment> segments, RoomChords.Chord chord, DimensionType type)
        {
            double z = room.Level.ProjectElevation;
            var from = new XYZ(chord.X1, chord.Y1, z);
            var to = new XYZ(chord.X2, chord.Y2, z);
            var references = new ReferenceArray();
            foreach (var end in new[] { new { Segment = segments[chord.From], At = from }, new { Segment = segments[chord.To], At = to } })
            {
                Reference reference = ReferenceAt(doc, view, end.Segment, end.At, (to - from).Normalize(), out string reason);
                if (reference == null)
                {
                    return new Measure { Reason = reason };
                }

                references.Append(reference);
            }

            Line line = Line.CreateBound(from, to);
            Dimension dimension = type == null
                ? doc.Create.NewDimension(view, line, references)
                : doc.Create.NewDimension(view, line, references, type);
            doc.Regenerate();
            double measured = dimension?.Value ?? 0;
            if (Math.Abs(measured - chord.Length) > Millimeter)
            {
                if (dimension != null)
                {
                    doc.Delete(dimension.Id);
                }

                return new Measure { Reason = "Revit measured something else than the distance between the walls, so the dimension was left out." };
            }

            return new Measure { Id = dimension.Id, Length = Math.Round(UnitConversion.ToMillimeters(measured), 1) };
        }

        /// <summary>What Revit can attach a dimension to at one end: the face of a wall or column, or a separation line.</summary>
        private static Reference ReferenceAt(Document doc, View view, BoundarySegment segment, XYZ point, XYZ direction, out string reason)
        {
            reason = null;
            Element element = doc.GetElement(segment.ElementId);
            if (element is RevitLinkInstance)
            {
                reason = "One of the walls is in a linked model.";
                return null;
            }

            Reference found = element is ModelCurve separator ? separator.GeometryCurve.Reference
                : element is Wall wall && wall.WallType.Kind != WallKind.Curtain ? SideAt(wall, point, direction)
                : null;
            found = found ?? (element == null ? null : FaceAt(element, view, point, direction));
            if (found == null)
            {
                reason = $"There is no face to dimension to on {(element == null ? "one side" : $"'{element.Name}' ({element.Id.GetValue()})")}.";
            }

            return found;
        }

        private static Reference SideAt(Wall wall, XYZ point, XYZ direction) =>
            new[] { ShellLayerType.Interior, ShellLayerType.Exterior }
                .SelectMany(side => HostObjectUtils.GetSideFaces(wall, side))
                .FirstOrDefault(r => wall.GetGeometryObjectFromReference(r) is PlanarFace face && Passes(face, point, direction));

        private static Reference FaceAt(Element element, View view, XYZ point, XYZ direction)
        {
            GeometryElement geometry = element.get_Geometry(new Options { ComputeReferences = true, View = view });
            return geometry == null
                ? null
                : Solids(geometry)
                    .SelectMany(s => s.Faces.Cast<Face>())
                    .OfType<PlanarFace>()
                    .FirstOrDefault(f => f.Reference != null && Passes(f, point, direction))?.Reference;
        }

        private static IEnumerable<Solid> Solids(GeometryElement geometry) => geometry.SelectMany(o =>
            o is Solid solid ? new[] { solid }
            : o is GeometryInstance instance ? Solids(instance.GetInstanceGeometry())
            : Enumerable.Empty<Solid>());

        /// <summary>Whether the face's plane goes through the point, square to the dimension.</summary>
        private static bool Passes(PlanarFace face, XYZ point, XYZ direction) =>
            Math.Abs(Math.Abs(face.FaceNormal.DotProduct(direction)) - 1) < 1e-6
            && Math.Abs((point - face.Origin).DotProduct(face.FaceNormal)) < Millimeter;
    }
}
