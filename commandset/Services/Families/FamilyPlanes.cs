using Autodesk.Revit.DB;

namespace RevitMCPCommandSet.Services.Families
{
    /// <summary>The reference planes and levels that hold a family together, and the views that show them.</summary>
    internal sealed class FamilyPlanes
    {
        private readonly Document _doc;

        public FamilyPlanes(Document doc)
        {
            _doc = doc;
        }

        public sealed class PlaneInfo
        {
            public Element Element { get; set; }
            public string Name { get; set; }
            public int Axis { get; set; }

            /// <summary>In feet, along the axis.</summary>
            public double At { get; set; }

            public Reference Reference { get; set; }

            /// <summary>One of the planes every template has, through the origin.</summary>
            public bool IsOrigin { get; set; }
        }

        /// <summary>Those that face an axis, where they are now.</summary>
        public List<PlaneInfo> All()
        {
            var planes = new List<PlaneInfo>();
            foreach (ReferencePlane plane in new FilteredElementCollector(_doc).OfClass(typeof(ReferencePlane)))
            {
                Plane geometry = plane.GetPlane();
                int axis = FamilyGeometry.AxisOf(geometry.Normal);
                if (axis >= 0)
                {
                    planes.Add(new PlaneInfo
                    {
                        Element = plane, Name = plane.Name, Axis = axis, At = geometry.Origin[axis], Reference = plane.GetReference(),
                        IsOrigin = plane.get_Parameter(BuiltInParameter.DATUM_PLANE_DEFINES_ORIGIN)?.AsInteger() == 1
                    });
                }
            }

            foreach (Level level in new FilteredElementCollector(_doc).OfClass(typeof(Level)))
            {
                planes.Add(new PlaneInfo
                {
                    Element = level, Name = level.Name, Axis = 2, At = level.Elevation, Reference = level.GetPlaneReference(),
                    IsOrigin = Math.Abs(level.Elevation) < FamilyGeometry.Tolerance
                });
            }

            return planes;
        }

        /// <param name="name">Its name, or centerX, centerY and level, which work whatever the language of the template.</param>
        public PlaneInfo Find(string name)
        {
            List<PlaneInfo> all = All();
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "centerx": return Origin(all, 0);
                case "centery": return Origin(all, 1);
                case "level": return Origin(all, 2);
            }

            return all.FirstOrDefault(p => string.Equals(p.Name, name.Trim(), StringComparison.CurrentCultureIgnoreCase))
                ?? throw new ArgumentException(
                    $"The family has no reference plane '{name}'. It has: {string.Join(", ", all.Select(p => p.Name).Distinct())}. centerX, centerY and level also work.");
        }

        private static PlaneInfo Origin(List<PlaneInfo> all, int axis) =>
            all.Where(p => p.Axis == axis && Math.Abs(p.At) < FamilyGeometry.Tolerance).OrderByDescending(p => p.IsOrigin).FirstOrDefault()
            ?? throw new ArgumentException($"This family has no reference plane through the origin that faces {FamilyGeometry.AxisName(axis)}.");

        public PlaneInfo Create(string name, int axis, double at)
        {
            const double Reach = 2;
            XYZ from;
            XYZ to;
            XYZ cut;

            // In this order the plane faces the positive side of its axis.
            switch (axis)
            {
                case 0: (from, to, cut) = (new XYZ(at, Reach, 0), new XYZ(at, -Reach, 0), XYZ.BasisZ); break;
                case 1: (from, to, cut) = (new XYZ(-Reach, at, 0), new XYZ(Reach, at, 0), XYZ.BasisZ); break;
                default: (from, to, cut) = (new XYZ(Reach, 0, at), new XYZ(-Reach, 0, at), XYZ.BasisY); break;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("A reference plane needs a name.");
            }

            if (All().Any(p => string.Equals(p.Name, name.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            {
                throw new ArgumentException($"The family already has a reference plane '{name}'. Use it, or choose another name.");
            }

            ReferencePlane plane = _doc.FamilyCreate.NewReferencePlane(from, to, cut, ViewFacing(axis == 2 ? 1 : 2));
            plane.Name = name.Trim();
            _doc.Regenerate();
            return Find(name);
        }

        /// <summary>A view that looks along the axis: a plan for z, an elevation for x and y.</summary>
        public View ViewFacing(int axis)
        {
            ViewType[] drawn =
            {
                ViewType.FloorPlan, ViewType.EngineeringPlan, ViewType.Elevation, ViewType.Section, ViewType.Detail,
                ViewType.DraftingView, ViewType.DrawingSheet, ViewType.CeilingPlan
            };
            return new FilteredElementCollector(_doc)
                       .OfClass(typeof(View))
                       .Cast<View>()
                       .Where(v => !v.IsTemplate && drawn.Contains(v.ViewType) && FamilyGeometry.AxisOf(v.ViewDirection) == axis)
                       .OrderBy(v => Array.IndexOf(drawn, v.ViewType))
                       .FirstOrDefault()
                   ?? throw new InvalidOperationException(
                       $"This family has no view that looks along {FamilyGeometry.AxisName(axis)}, which is needed to draw there. Use another template.");
        }

        /// <summary>A dimension across planes that face the same axis.</summary>
        /// <param name="row">Keeps dimensions from being drawn over each other.</param>
        public Dimension Dimension(IReadOnlyList<PlaneInfo> planes, int row)
        {
            int axis = planes[0].Axis;
            if (planes.Count < 2 || planes.Any(p => p.Axis != axis))
            {
                throw new ArgumentException("A dimension needs at least two planes that face the same axis.");
            }

            List<PlaneInfo> ordered = planes.OrderBy(p => p.At).ToList();
            View view = ViewFacing(axis == 2 ? 1 : 2);
            int across = axis == 0 ? 1 : 0;
            XYZ start = FamilyGeometry.Place(FamilyGeometry.Direction(across) * -(1.5 + row * 0.25), axis, ordered[0].At);
            XYZ end = FamilyGeometry.Place(start, axis, ordered[ordered.Count - 1].At);
            if (start.DistanceTo(end) < FamilyGeometry.Tolerance)
            {
                throw new ArgumentException($"The planes {string.Join(" and ", planes.Select(p => $"'{p.Name}'"))} are at the same place.");
            }

            var references = new ReferenceArray();
            ordered.ForEach(p => references.Append(p.Reference));
            return _doc.FamilyCreate.NewLinearDimension(view, Line.CreateBound(start, end), references);
        }
    }
}
