using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Newtonsoft.Json.Linq;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Executors;
using RevitMCPCommandSet.Commands.Architecture;
using TUnit.Core;
using TUnit.Core.Executors;

namespace RevitMCPCommandSet.Tests.Architecture;

public class StairCommandsTests : RevitApiTest
{
    private static Document _doc;
    private static Level _bottom, _top;
    private static long _stairType, _railingType;

    [Before(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Setup()
    {
        _doc = TestModels.Architecture(Application);
        List<Level> levels = TestModels.All<Level>(_doc).OrderBy(l => l.Elevation).ToList();
        (_bottom, _top) = (levels[0], levels[1]);
        TestModels.Change(_doc, () => _top.Elevation = _bottom.Elevation + 2880 / 304.8);
        _stairType = TestModels.All<StairsType>(_doc).First(t => t.MaxRiserHeight * 304.8 >= 180 && t.MinTreadDepth * 304.8 <= 280).Id.Value;
        _railingType = TestModels.All<RailingType>(_doc).First().Id.Value;
    }

    [After(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Cleanup() => _doc?.Close(false);

    [Test]
    [Arguments("straight", 0, 1)]
    [Arguments("landing", 5000, 2)]
    [Arguments("l", 10000, 2)]
    [Arguments("u", 15000, 2)]
    public async Task CreateStairs_ReachesTheTopWithinTheRules(string shape, int y, int runs)
    {
        JToken stair = Create(shape, y, true);

        await Assert.That(stair["risers"]!.Value<int>()).IsEqualTo(16);
        await Assert.That(stair["riser"]!.Value<double>()).IsEqualTo(180);
        await Assert.That(stair["tread"]!.Value<double>()).IsEqualTo(280);
        await Assert.That(stair["height"]!.Value<double>()).IsEqualTo(2880);
        await Assert.That(stair["runs"]!.Count()).IsEqualTo(runs);
        await Assert.That(stair["landings"]!.Value<int>()).IsEqualTo(runs - 1);
        await Assert.That(stair["problems"]!.ToString()).IsEqualTo("[]");
        await Assert.That(stair["railingIds"]!.Count()).IsGreaterThanOrEqualTo(2);

        // The first riser is where it was asked for, and the run is centered on it.
        var first = (StairsRun)((Stairs)_doc.GetElement(stair["id"]!.Id())).GetStairsRuns().Select(_doc.GetElement).OrderBy(r => ((StairsRun)r).BaseElevation).First();
        List<XYZ> outline = first.GetFootprintBoundary().Select(c => c.GetEndPoint(0) * 304.8).ToList();
        await Assert.That(outline.Min(p => p.X)).IsEqualTo(0).Within(1);
        await Assert.That(outline.Min(p => p.Y)).IsEqualTo(y - 600).Within(1);
        await Assert.That(outline.Max(p => p.Y)).IsEqualTo(y + 600).Within(1);
    }

    [Test]
    public async Task CreateStairs_RefusesWhatTheTypeDoesNotTake_AndLeavesNothing()
    {
        int before = TestModels.All<Stairs>(_doc).Count();

        string refusal = CommandRunner.Refusal<CreateStairsCommand>(_doc, new
        {
            stairs = new[] { new { bottomLevel = _bottom.Name, topLevel = _top.Name, typeId = _stairType, start = new { x = 0, y = 30000 }, risers = 8 } }
        });

        await Assert.That(refusal).Contains("takes risers up to");
        await Assert.That(TestModels.All<Stairs>(_doc).Count()).IsEqualTo(before);
    }

    [Test]
    public async Task CheckStairs_SaysWhatIsOutsideTheLimits()
    {
        long id = Create("straight", 20000, false)["id"]!.Value<long>();

        JToken stair = CommandRunner.Run<CheckStairsCommand>(_doc, new { stairIds = new[] { id }, limits = new { maxRiser = 175, minWidth = 1500 } })["stairs"]![0]!;

        await Assert.That(stair["problems"]!.Count()).IsEqualTo(2);
        await Assert.That(stair["problems"]![0]!.Value<string>()).StartsWith("riser: 180 mm");
    }

    [Test]
    public async Task CreateRailings_OnStairs_AndAlongAPath()
    {
        JToken stair = Create("straight", 25000, false);
        await Assert.That(stair["railingIds"]!.Count()).IsEqualTo(0);

        JToken onStair = CommandRunner.Run<CreateRailingsCommand>(_doc, new { railings = new[] { new { typeId = _railingType, hostId = stair["id"] } } })["railings"]!;
        string again = CommandRunner.Refusal<CreateRailingsCommand>(_doc, new { railings = new[] { new { typeId = _railingType, hostId = stair["id"] } } });
        JToken onPath = CommandRunner.Run<CreateRailingsCommand>(_doc, new
        {
            railings = new[]
            {
                new
                {
                    typeId = _railingType, level = _top.Name, offset = 50,
                    path = new { points = new[] { new { x = 0, y = 35000 }, new { x = 3000, y = 35000 }, new { x = 3000, y = 37000 } } }
                }
            }
        })["railings"]![0]!;

        await Assert.That(onStair.Count()).IsEqualTo(2);
        await Assert.That(onStair[0]!["hostId"]!.Value<long>()).IsEqualTo(stair["id"]!.Value<long>());
        await Assert.That(again).Contains("already has the railings");
        await Assert.That(onPath["length"]!.Value<double>()).IsEqualTo(5000);
        await Assert.That(_doc.GetElement(onPath["id"]!.Id()).get_BoundingBox(null).Min.Z * 304.8).IsGreaterThan(2880);
    }

    private static JToken Create(string shape, int y, bool railings) => CommandRunner.Run<CreateStairsCommand>(_doc, new
    {
        stairs = new[]
        {
            new { bottomLevel = _bottom.Name, topLevel = _top.Name, typeId = _stairType, shape, start = new { x = 0, y }, railings }
        }
    })["stairs"]![0]!;
}
