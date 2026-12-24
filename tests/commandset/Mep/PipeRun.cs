using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;

namespace RevitMCPCommandSet.Tests.Mep;

/// <summary>A drain made of straight pipes and the elbows between them, for the tests to work on.</summary>
internal sealed class PipeRun
{
    public List<Pipe> Pipes { get; private set; }

    public PipingSystemType System { get; private set; }

    public long[] Ids => Pipes.Select(p => p.Id.Value).ToArray();

    /// <param name="points">In mm. Each pipe goes from one to the next.</param>
    public static PipeRun Create(Document doc, params (double X, double Y, double Z)[] points) => TestModels.Change(doc, () =>
    {
        PipingSystemType system = TestModels.All<PipingSystemType>(doc).First(s => s.SystemClassification == MEPSystemClassification.Sanitary);
        PipeType type = TestModels.All<PipeType>(doc)
            .First(t => t.RoutingPreferenceManager.GetNumberOfRules(RoutingPreferenceRuleGroupType.Elbows) > 0);
        Level level = TestModels.All<Level>(doc).OrderBy(l => l.Elevation).First();
        XYZ[] corners = points.Select(p => new XYZ(p.X, p.Y, p.Z) / 304.8).ToArray();
        var pipes = new List<Pipe>();
        for (int i = 1; i < corners.Length; i++)
        {
            Pipe pipe = Pipe.Create(doc, system.Id, type.Id, level.Id, corners[i - 1], corners[i]);
            pipe.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(50 / 304.8);
            pipes.Add(pipe);
        }

        doc.Regenerate();
        for (int i = 1; i < pipes.Count; i++)
        {
            doc.Create.NewElbowFitting(EndAt(pipes[i - 1], corners[i]), EndAt(pipes[i], corners[i]));
        }

        return new PipeRun { Pipes = pipes, System = system };
    });

    public static Connector EndAt(Pipe pipe, XYZ point) =>
        pipe.ConnectorManager.Connectors.Cast<Connector>().OrderBy(c => c.Origin.DistanceTo(point)).First();
}
