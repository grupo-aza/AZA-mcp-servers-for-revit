using Autodesk.Revit.DB;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Services.Families
{
    /// <summary>Turns the points of a request into Revit curves on a plane that faces x, y or z.</summary>
    internal static class FamilyGeometry
    {
        public const double Tolerance = 0.01 / 304.8;

        public static int AxisIndex(string axis)
        {
            switch ((axis ?? "").Trim().ToLowerInvariant())
            {
                case "x": return 0;
                case "y": return 1;
                case "z": return 2;
                default: throw new ArgumentException($"'{axis}' is not an axis. Use x, y or z.");
            }
        }

        public static string AxisName(int axis) => "xyz".Substring(axis, 1);

        public static XYZ Direction(int axis) => axis == 0 ? XYZ.BasisX : axis == 1 ? XYZ.BasisY : XYZ.BasisZ;

        /// <summary>The axis a direction is parallel to, or -1.</summary>
        public static int AxisOf(XYZ direction)
        {
            for (int i = 0; i < 3; i++)
            {
                if (Math.Abs(Math.Abs(direction[i]) - 1) < 1e-6)
                {
                    return i;
                }
            }

            return -1;
        }

        public static XYZ Place(XYZ point, int axis, double at) =>
            new XYZ(axis == 0 ? at : point.X, axis == 1 ? at : point.Y, axis == 2 ? at : point.Z);

        /// <summary>A closed profile.</summary>
        public static CurveArray Loop(LoopSpec loop, int axis, double at, double diameter) =>
            ToArray(loop?.Center != null ? Circle(loop.Center, diameter, axis, at) : Path(loop?.Points, true, axis, at));

        public static CurveArray ToArray(IEnumerable<Curve> curves)
        {
            var array = new CurveArray();
            foreach (Curve curve in curves)
            {
                array.Append(curve);
            }

            return array;
        }

        /// <summary>Two halves, because Revit's sketches don't take a whole circle.</summary>
        public static List<Curve> Circle(PointMm center, double diameter, int axis, double at)
        {
            if (diameter <= 0)
            {
                throw new ArgumentException("A circle needs a diameter greater than zero. If it comes from a parameter, give the parameter a value.");
            }

            XYZ middle = Place(center.ToXyz(), axis, at);
            XYZ right = Direction((axis + 1) % 3);
            XYZ up = Direction((axis + 2) % 3);
            return new List<Curve>
            {
                Arc.Create(middle, diameter / 2, 0, Math.PI, right, up),
                Arc.Create(middle, diameter / 2, Math.PI, 2 * Math.PI, right, up)
            };
        }

        public static List<Curve> Path(IReadOnlyList<PathPoint> points, bool closed, int axis, double at)
        {
            if (points == null || points.Count < (closed ? 3 : 2) && !points.Any(p => p.Via != null))
            {
                throw new ArgumentException(closed
                    ? "A closed outline needs at least three points, or center and diameter for a circle."
                    : "A line needs at least two points.");
            }

            List<XYZ> placed = points.Select(p => Place(new XYZ(p.X / 304.8, p.Y / 304.8, p.Z / 304.8), axis, at)).ToList();
            bool repeatsFirst = closed && placed[0].DistanceTo(placed[placed.Count - 1]) < Tolerance;
            int count = closed && !repeatsFirst ? placed.Count : placed.Count - 1;
            var curves = new List<Curve>();
            for (int i = 0; i < count; i++)
            {
                XYZ from = placed[i];
                XYZ to = placed[(i + 1) % placed.Count];
                if (from.DistanceTo(to) < 0.8 / 304.8)
                {
                    throw new ArgumentException(
                        $"Points {i + 1} and {(i + 1) % placed.Count + 1} are too close together. Revit draws nothing shorter than about 0.8 mm. " +
                        $"This outline is on a plane that faces {AxisName(axis)}, so its points differ in {(axis == 0 ? "y and z" : axis == 1 ? "x and z" : "x and y")}.");
                }

                curves.Add(points[i].Via == null
                    ? (Curve)Line.CreateBound(from, to)
                    : Arc.Create(from, to, Place(points[i].Via.ToXyz(), axis, at)));
            }

            return curves;
        }
    }
}
