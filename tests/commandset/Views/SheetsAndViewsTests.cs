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

    [Test]
    public async Task SetSheetCollections_LetsNumbersRepeat()
    {
        CommandRunner.Run<SetSheetCollectionsCommand>(_doc, new { collections = new[] { new { collection = "Hidro" }, new { collection = "PPCI" } } });
        JToken sheets = CommandRunner.Run<CreateSheetsCommand>(_doc, new
        {
            sheets = new[] { new { number = "C-01", collection = "Hidro" }, new { number = "C-01", collection = "PPCI" } }
        })["sheets"]!;
        string refusal = CommandRunner.Refusal<SetSheetCollectionsCommand>(_doc, new
        {
            collections = new[] { new { collection = "PPCI", sheetIds = new[] { sheets[0]!["id"] } } }
        });
        JToken after = CommandRunner.Run<SetSheetCollectionsCommand>(_doc, new
        {
            collections = new[] { new { collection = "Hidro", newName = "Hidrossanitário" } }, takeOut = new[] { sheets[1]!["id"] }
        })["collections"]!;

        await Assert.That(refusal).Contains("C-01");
        await Assert.That(after.Single(c => c["name"]!.Value<string>() == "Hidrossanitário")["sheets"]!.Count()).IsEqualTo(1);
        await Assert.That(after.Single(c => c["name"]!.Value<string>() == "PPCI")["sheets"]!.Count()).IsEqualTo(0);
    }

    [Test]
    [Arguments("None")]
    [Arguments("Clockwise")]
    [Arguments("Counterclockwise")]
    public async Task AlignViewsOnSheets_PutsTheSamePointAtTheSamePlace(string rotation)
    {
        long[] plans = [NewPlan("Alinhar 1 " + rotation), NewPlan("Alinhar 2 " + rotation), NewPlan("Alinhar 3 " + rotation)];
        TestModels.Change(_doc, () =>
        {
            // Different crops, so equal centers would not mean an aligned building.
            for (int i = 0; i < plans.Length; i++)
            {
                var view = (View)_doc.GetElement(new ElementId(plans[i]));
                BoundingBoxXYZ crop = view.CropBox;
                crop.Min = new XYZ(-10 - 5 * i, -10, crop.Min.Z);
                crop.Max = new XYZ(20, 15 + 8 * i, crop.Max.Z);
                view.CropBox = crop;
                view.CropBoxActive = true;
                view.Scale = i == 2 ? 200 : 100;
            }

            return 0;
        });
        JToken sheets = CommandRunner.Run<CreateSheetsCommand>(_doc, new { sheets = plans.Select((_, i) => new { number = $"AL-{rotation}-{i}" }) })["sheets"]!;
        for (int i = 0; i < plans.Length; i++)
        {
            CommandRunner.Run<PlaceViewsOnSheetCommand>(_doc, new { sheetId = sheets[i]!["id"], views = new[] { new { viewId = plans[i], x = 200 + 60 * i, y = 200 } } });
        }

        TestModels.Change(_doc, () =>
        {
            foreach (long plan in plans)
            {
                Port(plan).Rotation = Enum.Parse<ViewportRotation>(rotation);
            }

            return 0;
        });
        CommandRunner.Run<AlignViewsOnSheetsCommand>(_doc, new { referenceViewId = plans[0], viewIds = new[] { plans[1] } });
        string refusal = CommandRunner.Refusal<AlignViewsOnSheetsCommand>(_doc, new { referenceViewId = plans[0], viewIds = new[] { plans[2] } });

        await Assert.That(OnSheet(plans[0]).DistanceTo(OnSheet(plans[1]))).IsLessThan(1e-6);
        await Assert.That(Port(plans[0]).GetBoxCenter().DistanceTo(Port(plans[1]).GetBoxCenter())).IsGreaterThan(0.01);
        await Assert.That(refusal).Contains("scale");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CreateViews_Callout_ShowsItsBox(bool inSection)
    {
        long parent = inSection
            ? CommandRunner.Run<CreateViewsCommand>(_doc, new
            {
                views = new[] { new { type = "section", name = "Corte da chamada", from = new { x = 0, y = 0 }, to = new { x = 5000, y = 0 }, bottom = 0, top = 3000 } }
            })["views"]![0]!["id"]!.Value<long>()
            : NewPlan("Planta da chamada");
        object to = inSection ? new { x = 3000, y = 0, z = 1500 } : new { x = 3000, y = 1500, z = 0 };
        JToken callout = CommandRunner.Run<CreateViewsCommand>(_doc, new
        {
            views = new[] { new { type = "callout", name = "Detalhe " + inSection, sourceViewId = parent, from = new { x = 1000, y = 0, z = 0 }, to, scale = 10 } }
        })["views"]![0]!;

        var view = (View)_doc.GetElement(callout["id"]!.Id());
        await Assert.That(view.Scale).IsEqualTo(10);
        await Assert.That(Math.Abs((view.CropBox.Max.X - view.CropBox.Min.X) * 304.8 - 2000)).IsLessThan(1);
        await Assert.That(Math.Abs((view.CropBox.Max.Y - view.CropBox.Min.Y) * 304.8 - 1500)).IsLessThan(1);
    }

    private static Viewport Port(long viewId) => TestModels.All<Viewport>(_doc).Single(p => p.ViewId.Value == viewId);

    /// <summary>Where the model's origin falls on the sheet, by Revit's own transforms.</summary>
    private static XYZ OnSheet(long viewId)
    {
        Transform toView = ((View)_doc.GetElement(new ElementId(viewId))).GetModelToProjectionTransforms().Single().GetModelToProjectionTransform();
        XYZ point = Port(viewId).GetProjectionToSheetTransform().OfPoint(toView.OfPoint(XYZ.Zero));
        return new XYZ(point.X, point.Y, 0);
    }

    private static long NewPlan(string name)
    {
        string level = TestModels.All<Level>(_doc).OrderBy(l => l.Elevation).First().Name;
        return CommandRunner.Run<CreateViewsCommand>(_doc, new { views = new[] { new { type = "floorPlan", name, level } } })
            ["views"]![0]!["id"]!.Value<long>();
    }
}
