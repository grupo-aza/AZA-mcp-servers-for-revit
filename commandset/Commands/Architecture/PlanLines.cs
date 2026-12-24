using Autodesk.Revit.DB;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    /// <summary>Points joined by straight lines, one after the other.</summary>
    public sealed class PointPath
    {
        public List<PointMm> Points { get; set; }

        /// <summary>Whether the last point is joined to the first.</summary>
        public bool Closed { get; set; }
    }

    internal static class PlanLines
    {
        /// <param name="height">In feet. The points' own z doesn't count.</param>
        public static List<Line> Flat(Document doc, PointPath path, double height)
        {
            List<XYZ> points = (path?.Points ?? new List<PointMm>()).Select(p => p.ToXyz()).Select(p => new XYZ(p.X, p.Y, height)).ToList();
            double shortest = doc.Application.ShortCurveTolerance;
            if (path?.Closed == true && points.Count > 2 && points[0].DistanceTo(points[points.Count - 1]) > shortest)
            {
                points.Add(points[0]);
            }

            if (points.Count < 2)
            {
                throw new ArgumentException("A line needs at least two points.");
            }

            var lines = new List<Line>();
            for (int i = 1; i < points.Count; i++)
            {
                lines.Add(points[i].DistanceTo(points[i - 1]) > shortest
                    ? Line.CreateBound(points[i - 1], points[i])
                    : throw new ArgumentException($"Points {i} and {i + 1} are less than 1 mm apart."));
            }

            return lines;
        }

        public static CurveArray Closed(Document doc, List<PointMm> points, double height)
        {
            if (points == null || points.Count < 3)
            {
                throw new ArgumentException("An outline needs at least three points.");
            }

            return ToArray(Flat(doc, new PointPath { Points = points, Closed = true }, height));
        }

        public static CurveArray ToArray(IEnumerable<Curve> curves)
        {
            var array = new CurveArray();
            foreach (Curve curve in curves)
            {
                array.Append(curve);
            }

            return array;
        }
    }
}
