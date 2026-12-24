using Autodesk.Revit.DB;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>Brings the points the AI gives onto the plane where a view's annotations are drawn.</summary>
    public sealed class ViewPlane
    {
        private readonly XYZ _origin;
        private readonly XYZ _normal;

        public ViewPlane(View view)
        {
            if (view is View3D || view is ViewSchedule)
            {
                throw new ArgumentException($"'{view.Name}' ({view.ViewType}) doesn't take detail annotations. Use a plan, section, elevation, drafting view, legend or sheet.");
            }

            // Revit documents the origin of a plan as not meaningful, so its level gives the height.
            _origin = view.GenLevel != null && view is ViewPlan ? XYZ.BasisZ * view.GenLevel.ProjectElevation : view.Origin;
            _normal = view.ViewDirection;
            Right = view.RightDirection;
            Up = view.UpDirection;
        }

        public XYZ Right { get; }

        public XYZ Up { get; }

        public XYZ Place(PointMm point) => Place(point.ToXyz());

        public XYZ Place(XYZ point) => point - _normal * (point - _origin).DotProduct(_normal);

        /// <summary>Straight lines through the points, one after the other.</summary>
        public List<Line> Path(IReadOnlyList<PointMm> points, bool closed, double shortest)
        {
            List<XYZ> placed = points.Select(Place).ToList();
            if (closed && placed.Count > 1 && placed[0].DistanceTo(placed[placed.Count - 1]) > shortest)
            {
                placed.Add(placed[0]);
            }

            var lines = new List<Line>();
            for (int i = 1; i < placed.Count; i++)
            {
                if (placed[i - 1].DistanceTo(placed[i]) < shortest)
                {
                    throw new ArgumentException(
                        $"Points {i} and {i + 1} are too close together in this view; Revit draws nothing shorter than about 0.8 mm. In sections and elevations, give z too.");
                }

                lines.Add(Line.CreateBound(placed[i - 1], placed[i]));
            }

            return lines;
        }
    }
}
