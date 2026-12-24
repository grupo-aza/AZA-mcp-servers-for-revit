using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Newtonsoft.Json.Linq;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Executors;
using RevitMCPCommandSet.Commands.Views;
using RevitMCPCommandSet.Tests.Mep;
using TUnit.Core;
using TUnit.Core.Executors;

namespace RevitMCPCommandSet.Tests.Views;

public class ViewGraphicsTests : RevitApiTest
{
    private static Document _doc;
    private static ViewPlan _plan;
    private static PipeRun _pipes;

    [Before(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Setup()
    {
        _doc = TestModels.Plumbing(Application);
        _pipes = PipeRun.Create(_doc, (0, 0, 1000), (3000, 0, 1000));
        PipingSystemType water = TestModels.All<PipingSystemType>(_doc).First(s => s.SystemClassification == MEPSystemClassification.DomesticColdWater);
        TestModels.Change(_doc, () => Pipe.Create(
            _doc, water.Id, _pipes.Pipes[0].GetTypeId(), _pipes.Pipes[0].ReferenceLevel.Id, new XYZ(0, 10, 3), new XYZ(10, 10, 3)));
        _plan = NewPlan();
    }

    [After(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Cleanup() => _doc?.Close(false);

    [Test]
    public async Task SetViewFilters_ColorsOneSystem()
    {
        JToken filter = CommandRunner.Run<SetViewFiltersCommand>(_doc, new
        {
            filters = new[]
            {
                new
                {
                    name = "Esgoto teste",
                    categories = new[] { "OST_PipeCurves" },
                    rules = new[] { new { parameter = "RBS_PIPING_SYSTEM_TYPE_PARAM", @operator = "equals", value = _pipes.System.Name } },
                    lineColor = new { r = 200, g = 100, b = 0 }
                }
            },
            viewIds = new[] { _plan.Id.Value }
        })["filters"]![0]!;
        ElementId id = filter["id"]!.Id();

        await Assert.That(filter["elementsInModel"]!.Value<int>()).IsEqualTo(1);
        await Assert.That(_plan.GetFilterOverrides(id).ProjectionLineColor.Red).IsEqualTo((byte)200);

        // Changing it by name keeps what isn't mentioned.
        CommandRunner.Run<SetViewFiltersCommand>(_doc, new { filters = new[] { new { name = "Esgoto teste", visible = false } }, viewIds = new[] { _plan.Id.Value } });
        await Assert.That(_plan.GetFilterVisibility(id)).IsFalse();
        await Assert.That(_plan.GetFilterOverrides(id).ProjectionLineColor.Red).IsEqualTo((byte)200);
        await Assert.That(TestModels.All<ParameterFilterElement>(_doc).Count(f => f.Name == "Esgoto teste")).IsEqualTo(1);
    }

    [Test]
    public async Task SetViewFilters_NumbersInTheProjectsUnit_AnyRule()
    {
        JToken Caught(string match, double diameter) => CommandRunner.Run<SetViewFiltersCommand>(_doc, new
        {
            filters = new[]
            {
                new
                {
                    name = "Diâmetro " + match + diameter,
                    categories = new[] { "OST_PipeCurves" },
                    rules = new object[]
                    {
                        new { parameter = "RBS_PIPE_DIAMETER_PARAM", @operator = "equals", value = diameter },
                        new { parameter = "RBS_PIPING_SYSTEM_TYPE_PARAM", @operator = "notEquals", value = _pipes.System.Name }
                    },
                    match
                }
            }
        })["filters"]![0]!["elementsInModel"]!;

        // The drain has 50 mm, and the water pipe the type's smallest size.
        await Assert.That(Caught("all", 50).Value<int>()).IsEqualTo(0);
        await Assert.That(Caught("any", 50).Value<int>()).IsEqualTo(2);
        await Assert.That(Caught("any", 75).Value<int>()).IsEqualTo(1);
    }

    [Test]
    public async Task SetViewTemplates_ControlsOnlyWhatWasAsked_AndThenOwnsTheFilters()
    {
        ViewPlan plan = NewPlan();
        JToken template = CommandRunner.Run<SetViewTemplatesCommand>(_doc, new
        {
            templates = new[]
            {
                new { fromViewId = plan.Id.Value, name = "Modelo teste", controls = new[] { "VIEW_SCALE", "VIS_GRAPHICS_FILTERS" }, applyTo = new[] { plan.Id.Value } }
            }
        })["templates"]![0]!;
        CommandRunner.Run<SetViewPropertiesCommand>(_doc, new { viewIds = new[] { template["id"] }, scale = 20 });
        string refusal = CommandRunner.Refusal<SetViewFiltersCommand>(_doc, new
        {
            filters = new[] { new { name = "Outro", categories = new[] { "OST_PipeCurves" } } }, viewIds = new[] { plan.Id.Value }
        });

        // The filters, and the scale's list and value.
        await Assert.That(template["controls"]!.Count()).IsEqualTo(3);
        await Assert.That(template["views"]!.Count()).IsEqualTo(1);
        await Assert.That(plan.Scale).IsEqualTo(20);
        await Assert.That(refusal).Contains("Modelo teste");
    }

    private static ViewPlan NewPlan() => TestModels.Change(_doc, () => ViewPlan.Create(
        _doc,
        TestModels.All<ViewFamilyType>(_doc).First(t => t.ViewFamily == ViewFamily.FloorPlan).Id,
        TestModels.All<Level>(_doc).OrderBy(l => l.Elevation).First().Id));
}
