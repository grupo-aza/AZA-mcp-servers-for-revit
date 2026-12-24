using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Commands.Views;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    public sealed class CreateAreaPlansRequest
    {
        public List<AreaPlanContent> Plans { get; set; }
    }

    public sealed class AreaPlanContent
    {
        /// <summary>An area plan to add to. Without it, a new one is made of the scheme and level.</summary>
        public long? ViewId { get; set; }

        public string Scheme { get; set; }
        public string Level { get; set; }
        public string Name { get; set; }
        public int? Scale { get; set; }
        public long? TemplateId { get; set; }
        public List<PointPath> Boundaries { get; set; }

        /// <summary>Draw the boundaries along the middle of the walls of the level's rooms, and one area for each.</summary>
        public bool FromRooms { get; set; }

        /// <summary>Only these rooms, with <see cref="FromRooms"/>.</summary>
        public List<long> RoomIds { get; set; }

        public List<NewArea> Areas { get; set; }

        /// <summary>Tag the new areas.</summary>
        public bool Tag { get; set; } = true;
    }

    public sealed class NewArea
    {
        public PointMm Position { get; set; }
        public string Name { get; set; }
        public string Number { get; set; }
    }

    /// <summary>Creates area plans, their boundaries and the areas in them.</summary>
    public class CreateAreaPlansCommand : ModelCommand<CreateAreaPlansRequest>
    {
        public override string CommandName => "create_area_plans";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateAreaPlansCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateAreaPlansRequest request)
        {
            CheckCount(request.Plans, "plans", 50);
            List<(ViewPlan View, List<Area> Areas)> made = null;
            Change(doc, "Create area plans", () => made = ForEach(request.Plans, "Plan", p => Draw(doc, p)));
            return new
            {
                success = true,
                plans = made.Select(m => new
                {
                    viewId = m.View.Id.GetValue(),
                    name = m.View.Name,
                    scheme = m.View.AreaScheme?.Name,
                    level = m.View.GenLevel?.Name,
                    total = Math.Round(m.Areas.Sum(a => UnitConversion.ToSquareMeters(a.Area)), 2),
                    areas = m.Areas.Select(a => new
                    {
                        id = a.Id.GetValue(), number = a.Number, name = NameOf(a), area = Math.Round(UnitConversion.ToSquareMeters(a.Area), 2)
                    })
                })
            };
        }

        private static (ViewPlan, List<Area>) Draw(Document doc, AreaPlanContent request)
        {
            ViewPlan view = request.ViewId.HasValue ? Existing(doc, request.ViewId.Value) : Create(doc, request);
            double height = view.GenLevel.ProjectElevation;
            SketchPlane plane = SketchPlane.Create(doc, view.GenLevel.Id);
            var wanted = new List<NewArea>(request.Areas ?? new List<NewArea>());
            var lines = new List<Line>();
            var arcs = new List<Curve>();
            foreach (PointPath path in request.Boundaries ?? new List<PointPath>())
            {
                lines.AddRange(PlanLines.Flat(doc, path, height));
            }

            if (request.FromRooms)
            {
                foreach (Room room in RoomsOf(doc, view.GenLevel, request.RoomIds))
                {
                    AddOutline(room, lines, arcs);
                    wanted.Add(new NewArea
                    {
                        Position = PointMm.From(((LocationPoint)room.Location).Point),
                        Name = room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString(),
                        Number = room.Number
                    });
                }
            }

            foreach (Curve curve in Merged(doc, lines, height).Concat(arcs))
            {
                doc.Create.NewAreaBoundaryLine(plane, curve, view);
            }

            doc.Regenerate();
            var areas = new List<Area>();
            foreach (NewArea item in wanted)
            {
                if (item.Position == null)
                {
                    throw new ArgumentException("An area needs position, a point inside its boundaries.");
                }

                XYZ point = item.Position.ToXyz();
                Area area = doc.Create.NewArea(view, new UV(point.X, point.Y));
                area.Name = string.IsNullOrWhiteSpace(item.Name) ? NameOf(area) : item.Name.Trim();
                area.Number = string.IsNullOrWhiteSpace(item.Number) ? area.Number : item.Number.Trim();
                doc.Regenerate();
                if (area.Area <= 0)
                {
                    throw new ArgumentException(
                        $"The area at ({item.Position.X}, {item.Position.Y}) isn't enclosed by boundary lines, or another area is already there.");
                }

                if (request.Tag)
                {
                    doc.Create.NewAreaTag(view, area, new UV(point.X, point.Y));
                }

                areas.Add(area);
            }

            return (view, areas);
        }

        private static ViewPlan Existing(Document doc, long id)
        {
            var view = ModelLookup.Get<ViewPlan>(doc, id, "an area plan");
            return view.ViewType == ViewType.AreaPlan && !view.IsTemplate ? view : throw new ArgumentException($"'{view.Name}' is not an area plan.");
        }

        private static ViewPlan Create(Document doc, AreaPlanContent request)
        {
            List<AreaScheme> schemes = new FilteredElementCollector(doc).OfClass(typeof(AreaScheme)).Cast<AreaScheme>().ToList();
            ViewPlan view = ViewPlan.CreateAreaPlan(
                doc,
                ModelLookup.Match(schemes, request.Scheme, "area scheme").Id,
                ModelLookup.FindLevel(doc, request.Level ?? throw new ArgumentException("An area plan needs a level.")).Id);
            if (!string.IsNullOrWhiteSpace(request.Name))
            {
                view.Name = request.Name.Trim();
            }

            view.Scale = request.Scale ?? view.Scale;
            if (request.TemplateId.HasValue)
            {
                ViewSettings.ApplyTemplate(doc, view, request.TemplateId.Value);
            }

            return view;
        }

        private static List<Room> RoomsOf(Document doc, Level level, List<long> ids)
        {
            List<Room> rooms = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).OfType<Room>()
                .Where(r => r.LevelId == level.Id && r.Area > 0)
                .ToList();
            if (ids?.Count > 0)
            {
                rooms = ids.Distinct().Select(id => rooms.FirstOrDefault(r => r.Id.GetValue() == id)
                    ?? throw new ArgumentException($"{id} is not a placed room on '{level.Name}'.")).ToList();
            }

            return rooms.Count > 0 ? rooms : throw new ArgumentException($"There is no enclosed room on '{level.Name}'.");
        }

        private static void AddOutline(Room room, List<Line> lines, List<Curve> arcs)
        {
            var options = new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Center };
            foreach (Curve curve in room.GetBoundarySegments(options).SelectMany(loop => loop).Select(s => s.GetCurve()))
            {
                if (curve is Line line)
                {
                    lines.Add(line);
                }
                else if (!arcs.Any(a => a.Evaluate(0.5, true).DistanceTo(curve.Evaluate(0.5, true)) < 0.01))
                {
                    arcs.Add(curve);
                }
            }
        }

        private static IEnumerable<Curve> Merged(Document doc, List<Line> lines, double height) =>
            SharedLines.Merge(lines.Select(l => new SharedLines.Segment
                {
                    X1 = l.GetEndPoint(0).X, Y1 = l.GetEndPoint(0).Y, X2 = l.GetEndPoint(1).X, Y2 = l.GetEndPoint(1).Y
                }), doc.Application.ShortCurveTolerance)
                .Select(s => Line.CreateBound(new XYZ(s.X1, s.Y1, height), new XYZ(s.X2, s.Y2, height)));

        private static string NameOf(Area area) => area.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? area.Name;
    }
}
