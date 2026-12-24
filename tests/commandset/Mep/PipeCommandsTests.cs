using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Newtonsoft.Json.Linq;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Executors;
using RevitMCPCommandSet.Commands.Mep;
using TUnit.Core;
using TUnit.Core.Executors;

namespace RevitMCPCommandSet.Tests.Mep;

public class PipeCommandsTests : RevitApiTest
{
    private static readonly object[] TwoPercent = [new { slope = 2 }];

    private static Document _doc;

    [Before(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Setup() => _doc = TestModels.Plumbing(Application);

    [After(HookType.Class)]
    [HookExecutor<RevitThreadExecutor>]
    public static void Cleanup() => _doc?.Close(false);

    [Test]
    public async Task SetPipeSlope_FixesWhatCheckPipeNetworkReports()
    {
        PipeRun run = PipeRun.Create(_doc, (0, 0, 2000), (3000, 0, 2000), (3000, 3000, 2000));

        JObject before = Check(run);
        CommandRunner.Run<SetPipeSlopeCommand>(_doc, new { pipeIds = run.Ids, slope = 2, outlet = new { x = 0, y = 0, z = 2000 } });
        JObject after = Check(run);

        await Assert.That(before["belowMinimum"]!["count"]!.Value<int>()).IsEqualTo(2);
        await Assert.That(after["belowMinimum"]!["count"]!.Value<int>()).IsEqualTo(0);
        await Assert.That(after["openEnds"]!["count"]!.Value<int>()).IsEqualTo(2);

        // The outlet doesn't move, and the other end rises 2% of the way.
        double outlet = PipeRun.EndAt(run.Pipes[0], XYZ.Zero).Origin.Z * 304.8;
        double top = PipeRun.EndAt(run.Pipes[1], new XYZ(3000, 3000, 2000) / 304.8).Origin.Z * 304.8;
        await Assert.That(Math.Abs(outlet - 2000)).IsLessThan(0.5);
        await Assert.That(Math.Abs(top - 2120)).IsLessThan(3);
    }

    [Test]
    public async Task CheckPipeNetwork_ReportsLowPoint()
    {
        PipeRun run = PipeRun.Create(_doc, (0, 10000, 2100), (3000, 10000, 2000), (3000, 13000, 2100));

        JObject result = Check(run);

        await Assert.That(result["lowPoints"]!["count"]!.Value<int>()).IsEqualTo(1);
        await Assert.That(result["ok"]!.Value<bool>()).IsFalse();
    }

    [Test]
    public async Task NumberStacks_GivesOneNameToEachStack()
    {
        PipeRun left = PipeRun.Create(_doc, (0, 20000, 0), (0, 20000, 3000));
        PipeRun right = PipeRun.Create(_doc, (4000, 20000, 0), (4000, 20000, 3000));
        string comments = LabelUtils.GetLabelFor(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);

        CommandRunner.Run<NumberStacksCommand>(_doc, new
        {
            groups = new[] { new { systemTypes = new[] { left.System.Name }, prefix = "TQ-" } },
            parameterName = comments
        });

        var names = new[] { left, right }.Select(r => r.Pipes[0].get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS).AsString()).ToList();
        await Assert.That(names.Distinct().Count()).IsEqualTo(2);
        await Assert.That(names.All(n => n.StartsWith("TQ-"))).IsTrue();
    }

    private static JObject Check(PipeRun run) =>
        CommandRunner.Run<CheckPipeNetworkCommand>(_doc, new { elementIds = run.Ids, minSlopes = TwoPercent });
}
