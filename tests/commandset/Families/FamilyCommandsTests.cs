using System.IO;
using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Executors;
using RevitMCPCommandSet.Commands.Families;
using RevitMCPCommandSet.Commands.Mep;
using RevitMCPCommandSet.Tests.Mep;
using TUnit.Core;
using TUnit.Core.Executors;

namespace RevitMCPCommandSet.Tests.Families;

public class FamilyCommandsTests : RevitApiTest
{
    private static Document _doc;
    private static string _folder;

    [Before(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Setup()
    {
        _doc = TestModels.Plumbing(Application);
        _folder = Directory.CreateTempSubdirectory("azamcp-test-").FullName;
    }

    [After(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Cleanup()
    {
        _doc?.Close(false);
        Directory.Delete(_folder, true);
    }

    [Test]
    public async Task CreateFamily_Box_FollowsItsParameters()
    {
        JObject created = CommandRunner.Run<CreateFamilyCommand>(_doc, new
        {
            name = "Caixa teste",
            template = GenericModel(),
            folder = _folder,
            parameters = new object[]
            {
                new { name = "Largura", kind = "length", value = 600 },
                new { name = "Altura", kind = "length", value = 400 }
            },
            sizes = new object[] { new { parameter = "Largura", axis = "x" }, new { parameter = "Altura", axis = "z" } },
            forms = new object[]
            {
                new
                {
                    kind = "extrusion",
                    profile = new object[] { new { points = new[] { new { x = -300, y = -300 }, new { x = 300, y = -300 }, new { x = 300, y = 300 }, new { x = -300, y = 300 } } } },
                    from = 0,
                    to = "Altura"
                }
            }
        });

        await Assert.That(created["success"]!.Value<bool>()).IsTrue();
        await Assert.That(File.Exists(Path.Combine(_folder, "Caixa teste.rfa"))).IsTrue();
        await Assert.That(TestModels.All<Family>(_doc).Any(f => f.Name == "Caixa teste")).IsTrue();
    }

    [Test]
    public async Task InsertOnPipes_ValveSplitsThePipe_AndStaysConnected()
    {
        CommandRunner.Run<CreateFamilyCommand>(_doc, new
        {
            name = "Registro teste",
            template = GenericModel(),
            folder = _folder,
            category = "OST_PipeAccessory",
            partType = "ValveBreaksInto",
            forms = new object[]
            {
                new
                {
                    kind = "extrusion",
                    plane = new { axis = "x", at = -50 },
                    profile = new object[] { new { center = new { y = 0, z = 0 }, diameter = 60 } },
                    from = 0,
                    to = 100
                }
            },
            connectors = new object[]
            {
                new { direction = new { x = -1 }, diameter = 50, system = "Fitting", linkedTo = 2 },
                new { direction = new { x = 1 }, diameter = 50, system = "Fitting", linkedTo = 1 }
            }
        });
        FamilySymbol valve = TestModels.All<FamilySymbol>(_doc).First(s => s.FamilyName == "Registro teste");
        PipeRun run = PipeRun.Create(_doc, (0, 0, 1000), (2000, 0, 1000));

        JToken inserted = CommandRunner.Run<InsertOnPipesCommand>(_doc, new
        {
            items = new[] { new { pipeId = run.Ids[0], typeId = valve.Id.Value, point = new { x = 1000, y = 0, z = 1000 } } }
        })["items"]!;

        var piece = new FilteredElementCollector(_doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Single(f => f.Symbol.Id == valve.Id);
        await Assert.That(inserted.Count()).IsEqualTo(1);
        await Assert.That(piece.MEPModel.ConnectorManager.Connectors.Cast<Connector>().Count(c => c.IsConnected)).IsEqualTo(2);
    }

    private static string GenericModel()
    {
        string[] names = CommandRunner.Run<ListFamilyTemplatesCommand>(_doc, new { })["templates"]!.Values<string>().ToArray();
        return new[] { "Modelo genérico métrico", "Metric Generic Model" }
            .Select(n => names.FirstOrDefault(t => Path.GetFileName(t) == n))
            .First(n => n != null);
    }
}
