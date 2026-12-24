using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Executors;
using RevitMCPCommandSet.Commands.Schedules;
using TUnit.Core;
using TUnit.Core.Executors;

namespace RevitMCPCommandSet.Tests.Schedules;

public class ScheduleCommandsTests : RevitApiTest
{
    private static Document _doc;
    private static string _upperLevel;

    [Before(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Setup()
    {
        _doc = TestModels.Architecture(Application);
        List<Level> levels = TestModels.All<Level>(_doc).OrderBy(l => l.Elevation).ToList();
        _upperLevel = levels[1].Name;
        WallType type = TestModels.All<WallType>(_doc).First(t => t.Kind == WallKind.Basic);

        // Walls 3 m and 6 m long on the ground, and one of 9 m upstairs.
        TestModels.Change(_doc, () =>
        {
            Wall Wall(double y, double length, Level level) => Autodesk.Revit.DB.Wall.Create(
                _doc, Line.CreateBound(new XYZ(0, y, 0) / 304.8, new XYZ(length, y, 0) / 304.8), type.Id, level.Id, 3000 / 304.8, 0, false, false);
            return new[] { Wall(0, 3000, levels[0]), Wall(5000, 6000, levels[0]), Wall(10000, 9000, levels[1]) };
        });
    }

    [After(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Cleanup() => _doc?.Close(false);

    [Test]
    public async Task Filters_CompareNumbersInTheProjectsUnit_AndElementsByName()
    {
        double longWall = UnitUtils.ConvertFromInternalUnits(5000 / 304.8, _doc.GetUnits().GetFormatOptions(SpecTypeId.Length).GetUnitTypeId());

        JToken byLength = Create("Longas", new { field = "CURVE_ELEM_LENGTH", @operator = "greater", value = longWall });
        JToken byLevel = Create("De cima", new { field = "WALL_BASE_CONSTRAINT", @operator = "equals", value = _upperLevel });

        await Assert.That(Walls(byLength)).IsEqualTo(2);
        await Assert.That(Walls(byLevel)).IsEqualTo(1);

        // Fields that only filter don't become columns.
        await Assert.That(byLevel["fields"]!.Count(f => !f["hidden"]!.Value<bool>())).IsEqualTo(1);
    }

    [Test]
    public async Task EditSchedule_GroupsRowsAndAddsThemUp()
    {
        long id = Create("Agrupada")["id"]!.Value<long>();

        JToken edited = CommandRunner.Run<EditScheduleCommand>(_doc, new
        {
            scheduleId = id,
            name = "Paredes por tipo",
            fields = new object[] { new { field = "CURVE_ELEM_LENGTH", heading = "Comprimento", total = true }, new { field = "count" } },
            sortBy = new[] { new { field = "ELEM_TYPE_PARAM" } },
            itemized = false,
            fieldOrder = new[] { "Comprimento" }
        })["schedule"]!;

        var schedule = (ViewSchedule)_doc.GetElement(new ElementId(id));
        TableSectionData body = schedule.GetTableData().GetSectionData(SectionType.Body);
        await Assert.That(schedule.Name).IsEqualTo("Paredes por tipo");
        await Assert.That(edited["fields"]![0]!["heading"]!.Value<string>()).IsEqualTo("Comprimento");
        await Assert.That(schedule.GetCellText(SectionType.Body, body.LastRowNumber, 2)).IsEqualTo("3");
    }

    [Test]
    public async Task UnknownField_ListsTheOnesThatExist()
    {
        string refusal = CommandRunner.Refusal<CreateScheduleCommand>(_doc, new
        {
            category = "OST_Walls", name = "Errada", fields = new[] { new { field = "Não existe" } }
        });

        await Assert.That(refusal).Contains("Fields it can have");
        await Assert.That(refusal).Contains(LabelUtils.GetLabelFor(BuiltInParameter.CURVE_ELEM_LENGTH));
    }

    private static JToken Create(string name, params object[] filters) => CommandRunner.Run<CreateScheduleCommand>(_doc, new
    {
        category = "OST_Walls", name, fields = new[] { new { field = "ALL_MODEL_MARK" } }, filters
    })["schedule"]!;

    /// <summary>Elements in the schedule, which its number of rows doesn't tell: it counts headings too.</summary>
    private static int Walls(JToken schedule) =>
        new FilteredElementCollector(_doc, new ElementId(schedule["id"]!.Value<long>())).OfClass(typeof(Wall)).GetElementCount();
}
