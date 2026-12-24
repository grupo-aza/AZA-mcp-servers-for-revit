using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Executors;
using RevitMCPCommandSet.Commands.Views;
using TUnit.Core;
using TUnit.Core.Executors;

namespace RevitMCPCommandSet.Tests.Views;

public class SheetsAndViewsTests : RevitApiTest
{
    private static Document _doc;

    [Before(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Setup() => _doc = TestModels.Architecture(Application);

    [After(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Cleanup() => _doc?.Close(false);

    [Test]
    public async Task CreateViews_Section_LooksAcrossItsLine()
    {
        JToken view = CommandRunner.Run<CreateViewsCommand>(_doc, new
        {
            views = new[]
            {
                new { type = "section", name = "Corte teste", from = new { x = 0, y = 0 }, to = new { x = 5000, y = 0 }, bottom = 0, top = 3000, scale = 25 }
            }
        })["views"]![0]!;
        var section = (View)_doc.GetElement(view["id"]!.Id());

        // Drawn from left to right, the line looks up the plan. ViewDirection points back at the viewer.
        await Assert.That(section.ViewDirection.IsAlmostEqualTo(-XYZ.BasisY)).IsTrue();
        await Assert.That(section.Scale).IsEqualTo(25);
        await Assert.That(section.Name).IsEqualTo("Corte teste");
    }

    [Test]
    public async Task PlaceViewsOnSheet_ViewGoesWhereAsked_AndOnOneSheetOnly()
    {
        long viewId = NewPlan("Planta na prancha");
        JToken sheets = CommandRunner.Run<CreateSheetsCommand>(_doc, new
        {
            sheets = new[] { new { number = "T-01", name = "Primeira" }, new { number = "T-02", name = "Segunda" } }
        })["sheets"]!;

        JObject placed = CommandRunner.Run<PlaceViewsOnSheetCommand>(_doc, new
        {
            sheetId = sheets[0]!["id"],
            views = new[] { new { viewId, x = 300, y = 250 } }
        });
        string refusal = CommandRunner.Refusal<PlaceViewsOnSheetCommand>(_doc, new
        {
            sheetId = sheets[1]!["id"],
            views = new[] { new { viewId, x = 300, y = 250 } }
        });
        JToken listed = CommandRunner.Run<ListViewsCommand>(_doc, new { include = new[] { "sheets" }, search = "T-01" })
            ["sheets"]!["items"]![0]!["views"]![0]!;

        await Assert.That(placed["views"]!.Count()).IsEqualTo(1);
        await Assert.That(refusal).Contains("T-01");
        await Assert.That(Math.Abs(listed["center"]!["x"]!.Value<double>() - 300)).IsLessThan(1);
        await Assert.That(Math.Abs(listed["center"]!["y"]!.Value<double>() - 250)).IsLessThan(1);
    }

    [Test]
    public async Task ListViews_ContinuesWhereThePreviousPartEnded()
    {
        object include = new[] { "viewTypes" };
        JToken all = CommandRunner.Run<ListViewsCommand>(_doc, new { include })["viewTypes"]!;
        JToken first = CommandRunner.Run<ListViewsCommand>(_doc, new { include, limit = 5 })["viewTypes"]!;
        JToken rest = CommandRunner.Run<ListViewsCommand>(_doc, new { include, startIndex = first["nextStart"] })["viewTypes"]!;

        IEnumerable<long> Ids(JToken list) => list["items"]!.Select(i => i["id"]!.Value<long>());
        await Assert.That(string.Join(",", Ids(first).Concat(Ids(rest)))).IsEqualTo(string.Join(",", Ids(all)));
    }

    [Test]
    public async Task CreateSheets_RepeatedNumber_CreatesNone()
    {
        int before = TestModels.All<ViewSheet>(_doc).Count;

        CommandRunner.Refusal<CreateSheetsCommand>(_doc, new
        {
            sheets = new[] { new { number = "R-01" }, new { number = "R-01" } }
        });

        await Assert.That(TestModels.All<ViewSheet>(_doc).Count).IsEqualTo(before);
    }

    [Test]
    public async Task SetViewProperties_HidesCategory()
    {
        long viewId = NewPlan("Planta sem mobiliário");

        CommandRunner.Run<SetViewPropertiesCommand>(_doc, new { viewIds = new[] { viewId }, scale = 75, hideCategories = new[] { "OST_Furniture" } });

        var view = (View)_doc.GetElement(new ElementId(viewId));
        await Assert.That(view.Scale).IsEqualTo(75);
        await Assert.That(view.GetCategoryHidden(new ElementId(BuiltInCategory.OST_Furniture))).IsTrue();
    }

    private static long NewPlan(string name)
    {
        string level = TestModels.All<Level>(_doc).OrderBy(l => l.Elevation).First().Name;
        return CommandRunner.Run<CreateViewsCommand>(_doc, new { views = new[] { new { type = "floorPlan", name, level } } })
            ["views"]![0]!["id"]!.Value<long>();
    }
}
