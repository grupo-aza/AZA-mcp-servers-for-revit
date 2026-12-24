using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Executors;
using RevitMCPCommandSet.Commands.Annotation;
using RevitMCPCommandSet.Commands.AnnotationComponents;
using TUnit.Core;
using TUnit.Core.Executors;

namespace RevitMCPCommandSet.Tests.Annotation;

public class RoomAnnotationTests : RevitApiTest
{
    private static Document _doc;
    private static House _house;

    [Before(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Setup()
    {
        _doc = TestModels.Architecture(Application);
        _house = House.Build(_doc);
    }

    [After(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Cleanup() => _doc?.Close(false);

    [Test]
    public async Task DimensionRooms_MeasuresBetweenWallFaces_AndLeavesTheTagsFree()
    {
        JObject result = CommandRunner.Run<DimensionRoomsCommand>(_doc, new { viewId = _house.Plan.Id.Value });

        string Lengths(int room) => string.Join(",", result["rooms"]![room]!["dimensions"]!.Select(d => d["length"]!.Value<double>()));
        int bedroom = result["rooms"]!.ToList().FindIndex(r => r["roomId"]!.Value<long>() == _house.Bedroom.Id.Value);
        await Assert.That(result["created"]!.Value<int>()).IsEqualTo(4);
        await Assert.That(Lengths(bedroom)).IsEqualTo("4000,3000");
        await Assert.That(Lengths(1 - bedroom)).IsEqualTo("2500,3000");

        JToken overlaps = Check(_house.Plan);
        await Assert.That(overlaps["annotations"]!.Value<int>()).IsGreaterThanOrEqualTo(6);
        await Assert.That(overlaps["overlaps"]!.Value<int>()).IsEqualTo(0);
    }

    [Test]
    public async Task FindOverlappingAnnotations_FindsTheCoveredTag_AndChangesNothing()
    {
        var plan = (View)_doc.GetElement(TestModels.Change(_doc, () => _house.Plan.Duplicate(ViewDuplicateOption.WithDetailing)));
        TextNote note = TestModels.Change(_doc, () => TextNote.Create(
            _doc, plan.Id, ((LocationPoint)_house.Bathroom.Location).Point, "Texto por cima",
            _doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType)));

        // A tag drawn far away, whose leader passes over nothing that counts.
        var tag = (SpatialElementTag)new FilteredElementCollector(_doc, plan.Id).OfCategory(BuiltInCategory.OST_RoomTags).First(t => ((Autodesk.Revit.DB.Architecture.RoomTag)t).Room.Id == _house.Bedroom.Id);
        TestModels.Change(_doc, () =>
        {
            tag.HasLeader = true;
            tag.TagHeadPosition = House.Mm(2100, 6000);
            return 0;
        });

        JToken found = Check(plan);

        await Assert.That(found["overlaps"]!.Value<int>()).IsEqualTo(1);
        await Assert.That(new[] { "first", "second" }.Any(side => found["pairs"]![0]![side]!["id"]!.Value<long>() == note.Id.Value)).IsTrue();
        await Assert.That(tag.HasLeader).IsTrue();
        await Assert.That(tag.TagHeadPosition.DistanceTo(House.Mm(2100, 6000, tag.TagHeadPosition.Z * 304.8))).IsLessThan(1e-6);
    }

    private static JToken Check(View view) =>
        CommandRunner.Run<FindOverlappingAnnotationsCommand>(_doc, new { viewIds = new[] { view.Id.Value } })["views"]![0]!;
}
