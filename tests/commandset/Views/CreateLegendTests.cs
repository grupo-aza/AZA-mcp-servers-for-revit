using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Executors;
using RevitMCPCommandSet.Commands.Views;
using TUnit.Core;
using TUnit.Core.Executors;

namespace RevitMCPCommandSet.Tests.Views;

public class CreateLegendTests : RevitApiTest
{
    private static Document _doc;

    [Before(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Setup() => _doc = TestModels.WithLegends(Application);

    [After(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Cleanup() => _doc?.Close(false);

    [Test]
    public async Task CreateLegend_DrawsEachTypeInItsRow()
    {
        WallType[] types = TestModels.All<WallType>(_doc).Where(t => t.Kind == WallKind.Basic).Take(3).ToArray();

        JObject result = CommandRunner.Run<CreateLegendCommand>(_doc, new
        {
            name = "Paredes do teste",
            scale = 20,
            items = types.Select(t => (object)new { typeId = t.Id.Value, length = 1000, text = t.Name }).Append(new { text = "Só texto" })
        });

        var legend = (View)_doc.GetElement(result["legend"]!["id"]!.Id());
        List<Element> drawings = In(legend).Where(e => e.Category?.BuiltInCategory == BuiltInCategory.OST_LegendComponents).ToList();
        List<TextNote> texts = In(legend).OfType<TextNote>().OrderByDescending(t => t.get_BoundingBox(legend).Max.Y).ToList();
        await Assert.That(legend.Scale).IsEqualTo(20);
        await Assert.That(string.Join(",", drawings.Select(d => d.get_Parameter(BuiltInParameter.LEGEND_COMPONENT).AsElementId().Value).Order()))
            .IsEqualTo(string.Join(",", types.Select(t => t.Id.Value).Order()));
        await Assert.That(string.Join("|", texts.Select(t => t.Text.Trim()))).IsEqualTo(string.Join("|", types.Select(t => t.Name).Append("Só texto")));

        // Rows don't run into each other.
        List<BoundingBoxXYZ> rows = drawings.Select(d => d.get_BoundingBox(legend)).OrderByDescending(b => b.Max.Y).ToList();
        await Assert.That(rows.Zip(rows.Skip(1)).All(p => p.First.Min.Y > p.Second.Max.Y)).IsTrue();
        await Assert.That(rows.All(r => Math.Abs((r.Max.X - r.Min.X) * 304.8 - 1000) < 1)).IsTrue();
    }

    [Test]
    public async Task CreateLegend_WithoutAnyInTheModel_SaysWhatToAskFor()
    {
        Document empty = TestModels.Architecture(Application);
        string refusal = CommandRunner.Refusal<CreateLegendCommand>(empty, new { name = "Nenhuma" });
        empty.Close(false);

        await Assert.That(refusal).Contains("Ask the user to create an empty one");
    }

    private static IEnumerable<Element> In(View view) =>
        new FilteredElementCollector(_doc).WherePasses(new ElementOwnerViewFilter(view.Id)).WhereElementIsNotElementType();
}
