using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    internal static class StairReport
    {
        public static object Describe(Stairs stairs, StairLimits limits)
        {
            Document doc = stairs.Document;
            double riser = Mm(stairs.ActualRiserHeight), tread = Mm(stairs.ActualTreadDepth);
            List<StairsRun> runs = stairs.GetStairsRuns().Select(doc.GetElement).Cast<StairsRun>().OrderBy(r => r.BaseElevation).ToList();
            List<string> problems = limits.Check(riser, tread, runs.Select(r => (Mm(r.ActualRunWidth), Mm(r.Height))));
            if (stairs.ActualRisersNumber != stairs.DesiredRisersNumber)
            {
                problems.Add($"has {stairs.ActualRisersNumber} risers but needs {stairs.DesiredRisersNumber} to reach the top");
            }

            return new
            {
                id = stairs.Id.GetValue(),
                type = doc.GetElement(stairs.GetTypeId())?.Name,
                height = Mm(stairs.Height),
                risers = stairs.ActualRisersNumber,
                riser,
                tread,
                step = Math.Round(2 * riser + tread, 1),
                runs = runs.Select(r => new { risers = r.ActualRisersNumber, width = Mm(r.ActualRunWidth), height = Mm(r.Height) }).ToList(),
                landings = stairs.GetStairsLandings().Count,
                railingIds = stairs.GetAssociatedRailings().Select(id => id.GetValue()).ToList(),
                problems
            };
        }

        private static double Mm(double feet) => Math.Round(UnitConversion.ToMillimeters(feet), 1);
    }
}
