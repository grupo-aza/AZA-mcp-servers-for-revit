using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Newtonsoft.Json.Linq;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Executors;
using RevitMCPCommandSet.Commands.Architecture;
using RevitMCPCommandSet.Commands.Schedules;
using TUnit.Core;
using TUnit.Core.Executors;

namespace RevitMCPCommandSet.Tests.Architecture;

public class BuildingCommandsTests : RevitApiTest
{
    private const double CubicMeters = 0.028316846592;

    private static Document _doc;
    private static House _house;
    private static FloorType[] _floorTypes;

    [Before(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Setup()
    {
        _doc = TestModels.Architecture(Application);
        _house = House.Build(_doc);
        _floorTypes = TestModels.All<FloorType>(_doc).Where(t => !t.IsFoundationSlab && t.GetCompoundStructure() != null).Take(2).ToArray();
    }

    [After(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Cleanup() => _doc?.Close(false);

    [Test]
    public async Task CreateOpenings_Wall_TakesItsVolumeOut()
    {
        Wall wall = _house.Walls[2];
        double before = Volume(wall);

        CommandRunner.Run<CreateOpeningsCommand>(_doc, new
        {
            openings = new[] { new { hostId = wall.Id.Value, from = new { x = 1000, y = 3200, z = 1000 }, to = new { x = 2000, y = 3200, z = 1500 } } }
        });
        string refusal = CommandRunner.Refusal<CreateOpeningsCommand>(_doc, new
        {
            openings = new[] { new { hostId = wall.Id.Value, from = new { x = 1000, y = 9000, z = 1000 }, to = new { x = 2000, y = 9000, z = 1500 } } }
        });

        await Assert.That(Math.Abs(before - Volume(wall) - 1 * 0.5 * 0.2)).IsLessThan(0.0005);
        await Assert.That(refusal).Contains("outside the wall");
    }

    [Test]
    public async Task CreateOpenings_ShaftCutsEveryFloor()
    {
        List<Level> levels = TestModels.All<Level>(_doc).OrderBy(l => l.Elevation).ToList();
        Floor[] slabs = levels.Take(2).Select(l => TestModels.Change(_doc, () => Floor.Create(_doc,
            [CurveLoop.Create(Square(20000, 0, 4000).ToList<Curve>())], _floorTypes[0].Id, l.Id))).ToArray();
        double[] before = slabs.Select(Volume).ToArray();

        CommandRunner.Run<CreateOpeningsCommand>(_doc, new
        {
            openings = new[]
            {
                new
                {
                    points = new[] { new { x = 21000, y = 1000 }, new { x = 22000, y = 1000 }, new { x = 22000, y = 2000 }, new { x = 21000, y = 2000 } },
                    bottomLevel = levels[0].Name, topLevel = levels[1].Name, bottomOffset = -1000, topOffset = 500
                }
            }
        });

        double cut = _floorTypes[0].GetCompoundStructure().GetWidth() * 0.3048;
        await Assert.That(Math.Abs(before[0] - Volume(slabs[0]) - cut)).IsLessThan(0.001);
        await Assert.That(Math.Abs(before[1] - Volume(slabs[1]) - cut)).IsLessThan(0.001);
    }

    [Test]
    public async Task CreateRoomSeparators_DividesTheRoom()
    {
        // Away from the other tests' rooms: a box of walls with one room, and a line across it.
        Room room = TestModels.Change(_doc, () =>
        {
            foreach (Line line in Square(0, 20000, 4000))
            {
                Wall.Create(_doc, line, _house.Walls[0].WallType.Id, _house.Level.Id, 10, 0, false, false);
            }

            _doc.Regenerate();
            return _doc.Create.NewRoom(_house.Level, new UV(1000 / 304.8, 22000 / 304.8));
        });
        double before = room.Area;

        CommandRunner.Run<CreateRoomSeparatorsCommand>(_doc, new
        {
            viewId = _house.Plan.Id.Value, lines = new[] { new { points = new[] { new { x = 2000, y = 20000 }, new { x = 2000, y = 24000 } } } }
        });

        await Assert.That(Math.Abs(room.Area - before / 2)).IsLessThan(0.01);
    }

    [Test]
    public async Task SetTypeLayers_MakesATypeWithTheseLayers()
    {
        string material = TestModels.All<Material>(_doc).First().Name;
        JToken type = CommandRunner.Run<SetTypeLayersCommand>(_doc, new
        {
            types = new[]
            {
                new
                {
                    typeId = _house.Walls[0].WallType.Id.Value,
                    newName = "Bloco 14 com reboco",
                    layers = new object[]
                    {
                        new { function = "finish1", thickness = 25, material },
                        new { function = "structure", thickness = 140 },
                        new { function = "membrane", thickness = 0 },
                        new { function = "finish2", thickness = 15 }
                    }
                }
            }
        })["types"]![0]!;
        JToken read = CommandRunner.Run<GetTypeLayersCommand>(_doc, new { ids = new[] { type["typeId"] } })["types"]![0]!;

        await Assert.That(read["thickness"]!.Value<double>()).IsEqualTo(180);
        await Assert.That(string.Join(",", read["layers"]!.Select(l => l["core"]!.Value<bool>() ? "N" : "-"))).IsEqualTo("-,N,-,-");
        await Assert.That(read["layers"]![0]!["material"]!.Value<string>()).IsEqualTo(material);
        await Assert.That(_house.Walls[0].WallType.Width * 304.8).IsEqualTo(200).Within(0.01);
    }

    [Test]
    public async Task CreateRoomFloors_ChoosesTheTypeByRoomName()
    {
        JObject result = CommandRunner.Run<CreateRoomFloorsCommand>(_doc, new
        {
            rules = new[]
            {
                new { roomNames = new[] { "QUARTO", "suite" }, floorTypeId = _floorTypes[0].Id.Value, offset = 0, finishText = "Laminado" },
                new { roomNames = new[] { "banheiro" }, floorTypeId = _floorTypes[1].Id.Value, offset = -20, finishText = "Porcelanato" }
            }
        });
        JToken bedroom = result["floors"]!.Single(f => f["roomId"]!.Value<long>() == _house.Bedroom.Id.Value);
        JToken bathroom = result["floors"]!.Single(f => f["roomId"]!.Value<long>() == _house.Bathroom.Id.Value);

        await Assert.That(bedroom["area"]!.Value<double>()).IsEqualTo(12);
        await Assert.That(bathroom["area"]!.Value<double>()).IsEqualTo(7.5);
        await Assert.That(bathroom["type"]!.Value<string>()).IsEqualTo(_floorTypes[1].Name);
        await Assert.That(_doc.GetElement(bathroom["id"]!.Id()).get_BoundingBox(null).Max.Z * 304.8).IsEqualTo(-20).Within(0.01);
        await Assert.That(_house.Bedroom.get_Parameter(BuiltInParameter.ROOM_FINISH_FLOOR).AsString()).IsEqualTo("Laminado");
    }

    [Test]
    public async Task CreateAreaPlans_FromRoomsAndFromPoints_AndTheirSchedule()
    {
        string scheme = TestModels.All<AreaScheme>(_doc).First().Name;
        JToken plans = CommandRunner.Run<CreateAreaPlansCommand>(_doc, new
        {
            plans = new object[]
            {
                new { scheme, level = _house.Level.Name, name = "Áreas por ambiente", fromRooms = true, roomIds = new[] { _house.Bedroom.Id.Value, _house.Bathroom.Id.Value } }
            }
        })["plans"]!;
        string other = TestModels.All<AreaScheme>(_doc).Last().Name;
        JToken built = CommandRunner.Run<CreateAreaPlansCommand>(_doc, new
        {
            plans = new object[]
            {
                new
                {
                    scheme = other, level = _house.Level.Name, name = "Área total",
                    boundaries = new[] { new { points = new[] { new { x = -100, y = -100 }, new { x = 7000, y = -100 }, new { x = 7000, y = 3300 }, new { x = -100, y = 3300 } }, closed = true } },
                    areas = new[] { new { position = new { x = 1000, y = 1000 }, name = "Pavimento" } }
                }
            }
        })["plans"]![0]!;
        JToken schedule = CommandRunner.Run<CreateScheduleCommand>(_doc, new
        {
            category = "OST_Areas", areaScheme = other, name = "Quadro de áreas", fields = new[] { new { field = "ROOM_NAME" }, new { field = "ROOM_AREA" } }
        })["schedule"]!;

        // To the middle of the walls: 4.2 x 3.2 and 2.7 x 3.2 m.
        await Assert.That(string.Join(",", plans[0]!["areas"]!.Select(a => a["area"]!.Value<double>()).Order())).IsEqualTo(string.Join(",", 8.64, 13.44));
        await Assert.That(string.Join(",", plans[0]!["areas"]!.Select(a => a["name"]!.Value<string>()).Order())).IsEqualTo("Banheiro,Quarto");
        await Assert.That(built["total"]!.Value<double>()).IsEqualTo(24.14);
        await Assert.That(new FilteredElementCollector(_doc, new ElementId(schedule["id"]!.Value<long>())).GetElementCount()).IsEqualTo(1);
    }

    private static double Volume(Element element) =>
        element.get_Parameter(BuiltInParameter.HOST_VOLUME_COMPUTED).AsDouble() * CubicMeters;

    private static IEnumerable<Line> Square(double x, double y, double size)
    {
        XYZ[] corners = [House.Mm(x, y), House.Mm(x + size, y), House.Mm(x + size, y + size), House.Mm(x, y + size)];
        return corners.Select((c, i) => Line.CreateBound(c, corners[(i + 1) % 4]));
    }
}
