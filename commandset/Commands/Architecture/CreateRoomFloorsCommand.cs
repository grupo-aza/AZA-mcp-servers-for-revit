using System.Globalization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    public sealed class CreateRoomFloorsRequest
    {
        /// <summary>The first rule that fits a room is used.</summary>
        public List<RoomFloorRule> Rules { get; set; }

        /// <summary>Name or id. Without it, rooms of all levels.</summary>
        public string Level { get; set; }
    }

    public sealed class RoomFloorRule
    {
        /// <summary>Parts of room names, without regard to case or accents.</summary>
        public List<string> RoomNames { get; set; }

        public List<long> RoomIds { get; set; }
        public long FloorTypeId { get; set; }

        /// <summary>Where the top of the floor goes, in mm from the level.</summary>
        public double Offset { get; set; }

        /// <summary>Written in the room's floor finish.</summary>
        public string FinishText { get; set; }
    }

    /// <summary>Makes a floor with the shape of each room, with the type its rule says.</summary>
    public class CreateRoomFloorsCommand : ModelCommand<CreateRoomFloorsRequest>
    {
        public override string CommandName => "create_room_floors";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateRoomFloorsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        private sealed class Job
        {
            public Room Room { get; set; }
            public RoomFloorRule Rule { get; set; }
            public FloorType Type { get; set; }
            public Floor Floor { get; set; }
        }

        protected override object Run(UIApplication app, Document doc, CreateRoomFloorsRequest request)
        {
            CheckCount(request.Rules, "rules", 50);
            Level level = string.IsNullOrWhiteSpace(request.Level) ? null : ModelLookup.FindLevel(doc, request.Level);
            Dictionary<RoomFloorRule, FloorType> types = request.Rules.ToDictionary(r => r, r => ModelLookup.Get<FloorType>(doc, r.FloorTypeId, "a floor type"));
            List<Room> rooms = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).OfType<Room>()
                .Where(r => r.Area > 0 && (level == null || r.LevelId == level.Id))
                .ToList();
            CheckIds(request.Rules, rooms);

            List<Job> jobs = rooms
                .Select(r => new Job { Room = r, Rule = request.Rules.FirstOrDefault(rule => Fits(rule, r)) })
                .Where(j => j.Rule != null)
                .ToList();
            if (jobs.Count == 0)
            {
                throw new ArgumentException(
                    $"No enclosed room fits the rules. Rooms: {string.Join("; ", rooms.Select(NameOf).Distinct().OrderBy(n => n).Take(50))}.");
            }

            Change(doc, "Create room floors", () => ForEach(jobs, "Room", job =>
            {
                job.Type = types[job.Rule];
                try
                {
                    job.Floor = Create(doc, job);
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    throw new InvalidOperationException($"'{NameOf(job.Room)}' ({job.Room.Id.GetValue()}): {ex.Message}");
                }

                return true;
            }));

            List<Room> without = rooms.Except(jobs.Select(j => j.Room)).ToList();
            return new
            {
                success = true,
                floors = jobs.Select(j => new
                {
                    id = j.Floor.Id.GetValue(),
                    type = j.Type.Name,
                    roomId = j.Room.Id.GetValue(),
                    room = NameOf(j.Room),
                    area = Math.Round(UnitConversion.ToSquareMeters(j.Floor.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED).AsDouble()), 2)
                }),
                roomsWithoutRule = without.Select(r => new { id = r.Id.GetValue(), name = NameOf(r) })
            };
        }

        private static void CheckIds(List<RoomFloorRule> rules, List<Room> rooms)
        {
            foreach (RoomFloorRule rule in rules)
            {
                if (!(rule.RoomIds?.Count > 0) && !(rule.RoomNames?.Any(n => !string.IsNullOrWhiteSpace(n)) == true))
                {
                    throw new ArgumentException("Every rule needs roomNames or roomIds.");
                }

                foreach (long id in rule.RoomIds ?? new List<long>())
                {
                    if (rooms.All(r => r.Id.GetValue() != id))
                    {
                        throw new ArgumentException($"{id} is not an enclosed room on the levels asked for.");
                    }
                }
            }
        }

        private static bool Fits(RoomFloorRule rule, Room room) =>
            rule.RoomIds?.Contains(room.Id.GetValue()) == true
            || rule.RoomNames?.Any(n => !string.IsNullOrWhiteSpace(n) && CultureInfo.InvariantCulture.CompareInfo.IndexOf(
                NameOf(room), n.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0) == true;

        private static string NameOf(Room room) => room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? "";

        private static Floor Create(Document doc, Job job)
        {
            var options = new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish };

            // The outline first, then what stands inside it, such as columns.
            List<List<Curve>> loops = job.Room.GetBoundarySegments(options)
                .Select(loop => loop.Select(s => s.GetCurve()).ToList())
                .OrderByDescending(SizeOf)
                .ToList();
#if REVIT2022_OR_GREATER
            Floor floor = Floor.Create(doc, loops.Select(CurveLoop.Create).ToList(), job.Type.Id, job.Room.LevelId);
#else
            Floor floor = doc.Create.NewFloor(PlanLines.ToArray(loops[0]), job.Type, job.Room.Level, false);
            if (loops.Count > 1)
            {
                doc.Regenerate();
                foreach (List<Curve> hole in loops.Skip(1))
                {
                    doc.Create.NewOpening(floor, PlanLines.ToArray(hole), false);
                }
            }
#endif
            floor.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM).Set(job.Rule.Offset / 304.8);
            if (!string.IsNullOrWhiteSpace(job.Rule.FinishText))
            {
                job.Room.get_Parameter(BuiltInParameter.ROOM_FINISH_FLOOR).Set(job.Rule.FinishText.Trim());
            }

            return floor;
        }

        private static double SizeOf(List<Curve> loop)
        {
            List<XYZ> points = loop.SelectMany(c => c.Tessellate()).ToList();
            return (points.Max(p => p.X) - points.Min(p => p.X)) * (points.Max(p => p.Y) - points.Min(p => p.Y));
        }
    }
}
