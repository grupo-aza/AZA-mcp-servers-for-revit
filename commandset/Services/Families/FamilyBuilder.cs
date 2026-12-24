using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Services.Families
{
    /// <summary>
    /// Adds what a request describes to an open family. Everything is drawn first, at the sizes in the request, and
    /// only then do formulas and types get to change those sizes, so positions in the request mean what they say.
    /// </summary>
    internal sealed class FamilyBuilder
    {
        private readonly Document _doc;
        private readonly FamilyManager _manager;
        private readonly FamilyParameters _parameters;
        private readonly FamilyPlanes _planes;
        private readonly FamilyContent _content;
        private readonly HashSet<string> _alreadyThere;
        private readonly Dictionary<string, double> _drawnAt = new Dictionary<string, double>();
        private readonly Dictionary<string, GenericForm> _forms = new Dictionary<string, GenericForm>(StringComparer.CurrentCultureIgnoreCase);
        private readonly List<(ElementId Id, string What)> _locks = new List<(ElementId, string)>();
        private int _dimensions;

        public FamilyBuilder(Document doc, FamilyContent content)
        {
            _doc = doc;
            _manager = doc.FamilyManager;
            _parameters = new FamilyParameters(doc);
            _planes = new FamilyPlanes(doc);
            _content = content;
            _alreadyThere = new HashSet<string>(_parameters.All.Select(p => p.Definition.Name));
            Is2D = IsDrawing(doc);
        }

        /// <summary>Annotations and detail items, which have lines and regions instead of forms.</summary>
        public bool Is2D { get; }

        /// <summary>What was made but isn't quite what was asked.</summary>
        public List<string> Notes { get; } = new List<string>();

        public static bool IsDrawing(Document doc)
        {
            Category category = doc.OwnerFamily.FamilyCategory;
            return category != null && (category.CategoryType == CategoryType.Annotation
                || category.Id.GetIntValue() == (int)BuiltInCategory.OST_DetailComponents
                || category.Id.GetIntValue() == (int)BuiltInCategory.OST_ProfileFamilies);
        }

        /// <summary>Draws everything. Needs an open transaction.</summary>
        public void Draw()
        {
            SetCategory();
            if (_manager.CurrentType == null)
            {
                _manager.NewType(_content.Types.FirstOrDefault()?.Name ?? "Padrão");
            }

            Each(_content.Parameters, "Parameter", (spec, _) => AddParameter(spec));
            Each(_content.Planes, "Plane", (spec, _) => _planes.Create(spec.Name, FamilyGeometry.AxisIndex(spec.Axis), spec.At / 304.8));
            Each(_content.Sizes, "Size", (spec, _) => AddSize(spec));
            Each(_content.Dimensions, "Dimension", (spec, _) => AddDimension(spec));
            Each(_content.Forms, "Form", AddForm);
            CutWithVoids();
            AddConnectors();
            Each(_content.Lines, "Line", (spec, _) => AddLine(spec));
            Each(_content.Regions, "Region", (spec, _) => AddRegion(spec));
            Each(_content.Texts, "Text", (spec, _) => AddText(spec));
        }

        private static void Each<T>(IReadOnlyList<T> items, string what, Action<T, int> work)
        {
            for (int i = 0; i < (items?.Count ?? 0); i++)
            {
                try
                {
                    work(items[i], i);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"{what} {i + 1} of {items.Count}: {ex.Message}", ex);
                }
            }
        }

        private void SetCategory()
        {
            if (!string.IsNullOrWhiteSpace(_content.Category))
            {
                Category category = ModelLookup.FindCategory(_doc, _content.Category);
                if (_doc.OwnerFamily.FamilyCategory?.Id != category.Id)
                {
                    _doc.OwnerFamily.FamilyCategory = category;
                }
            }

            if (!string.IsNullOrWhiteSpace(_content.PartType))
            {
                if (!Enum.TryParse(_content.PartType, true, out PartType part))
                {
                    throw new ArgumentException($"'{_content.PartType}' is not a part type. Use one of: {string.Join(", ", Enum.GetNames(typeof(PartType)))}.");
                }

                Parameter parameter = _doc.OwnerFamily.get_Parameter(BuiltInParameter.FAMILY_CONTENT_PART_TYPE);
                if (parameter == null || parameter.IsReadOnly || !parameter.Set((int)part))
                {
                    throw new InvalidOperationException($"Families of the category '{_doc.OwnerFamily.FamilyCategory?.Name}' don't take the part type {part}.");
                }
            }
        }

        private void AddParameter(ParameterSpec spec)
        {
            FamilyParameter parameter = _parameters.Add(spec);
            JToken value = InitialValue(spec);
            if (value != null && !parameter.IsDeterminedByFormula && !_alreadyThere.Contains(parameter.Definition.Name))
            {
                _parameters.Set(parameter, value);
            }
        }

        /// <summary>The size to draw at: the parameter's own value, or the one in the first type that has it.</summary>
        private JToken InitialValue(ParameterSpec spec) => spec.Value
            ?? _content.Types.Select(t => t.Values.FirstOrDefault(v => Same(v.Key, spec.Name)).Value).FirstOrDefault(v => v != null);

        private static bool Same(string a, string b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.CurrentCultureIgnoreCase);

        /// <summary>The value of a length right now, in feet.</summary>
        private double Length(Measure measure, double otherwise = 0)
        {
            if (measure?.Parameter == null)
            {
                return measure?.Number / 304.8 ?? otherwise;
            }

            FamilyParameter parameter = _parameters.Find(measure.Parameter);
            if (parameter.StorageType != StorageType.Double)
            {
                throw new ArgumentException($"The parameter '{measure.Parameter}' isn't a length.");
            }

            double value = _manager.CurrentType.HasValue(parameter) ? _manager.CurrentType.AsDouble(parameter) ?? 0 : 0;
            return Math.Abs(value) > FamilyGeometry.Tolerance
                ? value
                : throw new ArgumentException(
                    $"The parameter '{measure.Parameter}' has no value yet. Give it one in parameters, also when it has a formula: it is the size used while drawing.");
        }

        private void AddSize(SizeSpec spec)
        {
            int axis = FamilyGeometry.AxisIndex(spec.Axis);
            double value = Length(new Measure { Parameter = spec.Parameter });
            var dimensioned = new List<FamilyPlanes.PlaneInfo>();
            if (spec.Centered ?? axis != 2)
            {
                string low = spec.Names?.ElementAtOrDefault(0) ?? spec.Parameter + " -";
                string high = spec.Names?.ElementAtOrDefault(1) ?? spec.Parameter + " +";
                FamilyPlanes.PlaneInfo center = _planes.Find(new[] { "centerX", "centerY", "level" }[axis]);
                dimensioned.Add(_planes.Create(low, axis, -value / 2));
                dimensioned.Add(_planes.Create(high, axis, value / 2));
                MakeEqual(new[] { dimensioned[0], center, dimensioned[1] });
            }
            else
            {
                FamilyPlanes.PlaneInfo from = _planes.Find(spec.From ?? new[] { "centerX", "centerY", "level" }[axis]);
                dimensioned.Add(from);
                dimensioned.Add(_planes.Create(spec.Names?.FirstOrDefault() ?? spec.Parameter + " +", axis, from.At + value));
            }

            Label(_planes.Dimension(dimensioned, _dimensions++), dimensioned, spec.Parameter);
        }

        private void AddDimension(DimensionSpec spec)
        {
            List<FamilyPlanes.PlaneInfo> planes = (spec.Planes ?? new List<string>()).Select(_planes.Find).ToList();
            if (spec.Equal == (spec.Parameter != null) || spec.Equal && planes.Count < 3 || !spec.Equal && planes.Count != 2)
            {
                throw new ArgumentException("A dimension either has a parameter and two planes, or is equal and has three planes or more.");
            }

            if (spec.Equal)
            {
                MakeEqual(planes);
                return;
            }

            _parameters.Find(spec.Parameter);
            Label(_planes.Dimension(planes, _dimensions++), planes, spec.Parameter);
        }

        private void MakeEqual(IReadOnlyList<FamilyPlanes.PlaneInfo> planes)
        {
            List<double> at = planes.Select(p => p.At).OrderBy(a => a).ToList();
            double step = (at[at.Count - 1] - at[0]) / (at.Count - 1);
            if (at.Where((a, i) => Math.Abs(a - at[0] - step * i) > FamilyGeometry.Tolerance).Any())
            {
                throw new ArgumentException($"The planes {string.Join(", ", planes.Select(p => $"'{p.Name}'"))} aren't equally spaced. Place them so before making them equal.");
            }

            _planes.Dimension(planes, _dimensions++).AreSegmentsEqual = true;
        }

        private void Label(Dimension dimension, IReadOnlyList<FamilyPlanes.PlaneInfo> planes, string name)
        {
            FamilyParameter parameter = _parameters.Find(name);
            Bind(parameter, Math.Abs(planes[0].At - planes[1].At));
            dimension.FamilyLabel = parameter;
        }

        /// <summary>
        /// Gives a new parameter the size it was drawn at. One that already rules other things must have that size,
        /// or labelling would move what is drawn next away from its coordinates.
        /// </summary>
        private void Bind(FamilyParameter parameter, double drawn)
        {
            string name = parameter.Definition.Name;
            bool isFixed = _drawnAt.TryGetValue(name, out double current);
            if (!isFixed && (_alreadyThere.Contains(name) || parameter.IsDeterminedByFormula))
            {
                current = _manager.CurrentType.AsDouble(parameter) ?? 0;
                isFixed = Math.Abs(current) > FamilyGeometry.Tolerance;
            }

            if (isFixed && Math.Abs(current - drawn) > 0.1 / 304.8)
            {
                throw new ArgumentException($"'{name}' is {current * 304.8:0.##} mm now, but here it measures {drawn * 304.8:0.##} mm. Draw at the parameter's current value.");
            }

            if (!isFixed)
            {
                _manager.Set(parameter, drawn);
            }

            _drawnAt[name] = drawn;
        }

        private void AddForm(FormSpec spec, int index)
        {
            if (Is2D)
            {
                throw new ArgumentException("A 2D family has no forms. Use lines, regions and texts.");
            }

            (SketchPlane sketch, int axis, double at) = WorkPlane(spec.Plane ?? new WorkPlaneSpec());
            GenericForm form;
            switch (spec.Kind)
            {
                case "extrusion": form = Extrude(spec, sketch, axis, at); break;
                case "blend": form = Blend(spec, sketch, axis, at); break;
                case "revolution": form = Revolve(spec, sketch, axis, at); break;
                case "sweep": form = Sweep(spec, sketch, axis, at); break;
                default: throw new ArgumentException($"'{spec.Kind}' is not a kind of form. Use extrusion, blend, revolution or sweep.");
            }

            _doc.Regenerate();
            _forms.Add(spec.Name ?? $"form {index + 1}", form);

            LockToPlanes(form, spec, axis);
            Dress(form, spec);
        }

        private (SketchPlane, int, double) WorkPlane(WorkPlaneSpec spec)
        {
            if (spec.Name != null)
            {
                FamilyPlanes.PlaneInfo host = _planes.Find(spec.Name);
                SketchPlane hosted = SketchPlane.Create(_doc, host.Element.Id);

                return (hosted, host.Axis, host.At);
            }

            int axis = FamilyGeometry.AxisIndex(spec.Axis);
            return (OnAxis(axis, spec.At / 304.8), axis, spec.At / 304.8);
        }

        private SketchPlane OnAxis(int axis, double at) => SketchPlane.Create(
            _doc, Plane.CreateByNormalAndOrigin(FamilyGeometry.Direction(axis), FamilyGeometry.Direction(axis) * at));

        private CurveArrArray Profile(List<LoopSpec> loops, int axis, double at)
        {
            if (loops == null || loops.Count == 0)
            {
                throw new ArgumentException("The form needs a profile.");
            }

            var profile = new CurveArrArray();
            loops.ForEach(l => profile.Append(FamilyGeometry.Loop(l, axis, at, l.Diameter == null ? 0 : Length(l.Diameter))));
            return profile;
        }

        private Extrusion Extrude(FormSpec spec, SketchPlane sketch, int axis, double at)
        {
            (Measure from, Measure to) = Ends(spec, out double start, out double end);
            if (FacesBack(sketch, axis, from, to))
            {
                (start, end) = (-end, -start);
            }

            Extrusion extrusion = _doc.FamilyCreate.NewExtrusion(!spec.Void, Profile(spec.Profile, axis, at), sketch, Math.Abs(start) + Math.Abs(end) + 1);
            extrusion.StartOffset = start;
            extrusion.EndOffset = end;
            Drive(extrusion, BuiltInParameter.EXTRUSION_START_PARAM, from);
            Drive(extrusion, BuiltInParameter.EXTRUSION_END_PARAM, to);
            _doc.Regenerate();
            LabelCircles(extrusion.Sketch, spec.Profile, axis, at);
            return extrusion;
        }

        private Blend Blend(FormSpec spec, SketchPlane sketch, int axis, double at)
        {
            if (spec.Profile?.Count != 1 || spec.TopProfile == null)
            {
                throw new ArgumentException("A blend needs one outline in profile and another in topProfile.");
            }

            (Measure from, Measure to) = Ends(spec, out double start, out double end);
            if (Math.Abs(start) > FamilyGeometry.Tolerance || from?.Parameter != null)
            {
                throw new ArgumentException("A blend starts on its plane, so leave from out. Move the plane instead.");
            }

            Blend blend = _doc.FamilyCreate.NewBlend(
                !spec.Void,
                FamilyGeometry.Loop(spec.TopProfile, axis, at + end, spec.TopProfile.Diameter == null ? 0 : Length(spec.TopProfile.Diameter)),
                Profile(spec.Profile, axis, at).get_Item(0),
                sketch);
            _doc.Regenerate();
            FacesBack(sketch, axis, from, to);
            Drive(blend, BuiltInParameter.BLEND_END_PARAM, to);
            LabelCircles(blend.BottomSketch, spec.Profile, axis, at);
            LabelCircles(blend.TopSketch, new List<LoopSpec> { spec.TopProfile }, axis, at + end);
            return blend;
        }

        /// <summary>
        /// Requests measure along the axis and Revit along the sketch's plane. Those agree on the planes made here, but
        /// a template's plane can face the other way, and then a parameter would push the form to the wrong side.
        /// </summary>
        private static bool FacesBack(SketchPlane sketch, int axis, Measure from, Measure to)
        {
            bool facesBack = sketch.GetPlane().Normal[axis] < 0;
            return !facesBack || from?.Parameter == null && to?.Parameter == null
                ? facesBack
                : throw new ArgumentException("This plane faces the negative side of its axis, so from and to must be numbers on it. Create a plane of your own there to use parameters.");
        }

        private (Measure, Measure) Ends(FormSpec spec, out double start, out double end)
        {
            if (spec.To == null)
            {
                throw new ArgumentException($"The {spec.Kind} needs to: how far it goes from its plane, as a number or the name of a parameter.");
            }

            start = Length(spec.From);
            end = Length(spec.To);
            if (Math.Abs(start - end) < 0.8 / 304.8)
            {
                throw new ArgumentException("from and to are the same.");
            }

            if (start < end)
            {
                return (spec.From, spec.To);
            }

            (start, end) = (end, start);
            return (spec.To, spec.From);
        }

        private Revolution Revolve(FormSpec spec, SketchPlane sketch, int axis, double at)
        {
            if (spec.AxisFrom == null || spec.AxisTo == null)
            {
                throw new ArgumentException("A revolution needs axisFrom and axisTo, two points of the line it turns around.");
            }

            Line around = Line.CreateBound(
                FamilyGeometry.Place(spec.AxisFrom.ToXyz(), axis, at), FamilyGeometry.Place(spec.AxisTo.ToXyz(), axis, at));
            Revolution revolution = _doc.FamilyCreate.NewRevolution(
                !spec.Void, Profile(spec.Profile, axis, at), sketch, around, spec.StartAngle * Math.PI / 180, spec.EndAngle * Math.PI / 180);
            _doc.Regenerate();
            LabelCircles(revolution.Sketch, spec.Profile, axis, at);
            return revolution;
        }

        private Sweep Sweep(FormSpec spec, SketchPlane sketch, int axis, double at)
        {
            if (spec.Path == null)
            {
                throw new ArgumentException("A sweep needs a path.");
            }

            if (spec.Profile?.Any(l => l.Diameter?.Parameter != null) == true)
            {
                throw new ArgumentException("The diameter of a sweep's profile can't follow a parameter. Give it as a number, or use an extrusion.");
            }

            CurveArray path = FamilyGeometry.ToArray(spec.Path.Center != null
                ? FamilyGeometry.Circle(spec.Path.Center, Length(spec.Path.Diameter), axis, at)
                : FamilyGeometry.Path(spec.Path.Points, false, axis, at));

            // Revit wants the profile on the XY plane and carries it to the start of the path.
            SweepProfile profile = _doc.Application.Create.NewCurveLoopsProfile(Profile(spec.Profile, 2, 0));
            return _doc.FamilyCreate.NewSweep(!spec.Void, path, sketch, profile, 0, ProfilePlaneLocation.Start);
        }

        private void Drive(Element element, BuiltInParameter driven, Measure measure)
        {
            if (measure?.Parameter != null)
            {
                Associate(element, element.get_Parameter(driven), measure.Parameter);
            }
        }

        private void Associate(Element element, Parameter driven, string name)
        {
            FamilyParameter parameter = _parameters.Find(name);
            if (driven == null || !_manager.CanElementParameterBeAssociated(driven))
            {
                throw new InvalidOperationException($"Revit doesn't let '{name}' control this part of a {element.GetType().Name}.");
            }

            _manager.AssociateElementParameterToFamilyParameter(driven, parameter);
        }

        /// <summary>Puts a diameter dimension with the parameter on each circle that has one.</summary>
        private void LabelCircles(Sketch sketch, List<LoopSpec> loops, int axis, double at)
        {
            foreach (LoopSpec loop in (loops ?? new List<LoopSpec>()).Where(l => l.Center != null && l.Diameter?.Parameter != null))
            {
                XYZ center = FamilyGeometry.Place(loop.Center.ToXyz(), axis, at);
                double radius = Length(loop.Diameter) / 2;
                List<Arc> arcs = sketch.Profile.Cast<CurveArray>().SelectMany(c => c.Cast<Curve>()).OfType<Arc>()
                    .Where(a => a.Center.DistanceTo(center) < FamilyGeometry.Tolerance && Math.Abs(a.Radius - radius) < FamilyGeometry.Tolerance)
                    .ToList();
                LabelArcs(arcs, axis, loop.Diameter.Parameter);
            }
        }

        private void LabelArcs(List<Arc> arcs, int axis, string name)
        {
            FamilyParameter parameter = _parameters.Find(name);
            if (arcs.Count == 0)
            {
                throw new InvalidOperationException($"Revit didn't keep the circle that '{name}' should control.");
            }

            Bind(parameter, arcs[0].Radius * 2);
            foreach (Arc arc in arcs)
            {
                Dimension dimension = _doc.FamilyCreate.NewDiameterDimension(_planes.ViewFacing(axis), arc.Reference, arc.Evaluate(0.5, true));
                dimension.FamilyLabel = parameter;
            }
        }

        /// <summary>Faces drawn exactly on a reference plane follow it, which is what makes the family parametric.</summary>
        private void LockToPlanes(GenericForm form, FormSpec spec, int axis)
        {
            List<FamilyPlanes.PlaneInfo> planes = _planes.All();
            var locked = new HashSet<string>();
            var free = new List<string>();
            foreach (PlanarFace face in Faces(form))
            {
                int faces = FamilyGeometry.AxisOf(face.FaceNormal);

                // The ends of an extrusion follow its own from and to.
                bool isEnd = (spec.Kind == "extrusion" || spec.Kind == "blend") && faces == axis;
                if (faces < 0 || face.Reference == null || isEnd && (IsDriven(face, spec, axis) || IsOnSketch(face, form, axis)))
                {
                    continue;
                }

                double at = face.Origin[faces];
                FamilyPlanes.PlaneInfo plane = planes
                    .Where(p => p.Axis == faces && Math.Abs(p.At - at) < FamilyGeometry.Tolerance)
                    .OrderByDescending(p => p.IsOrigin)
                    .FirstOrDefault();
                if (!locked.Add($"{faces} {at:0.00000}"))
                {
                    continue;
                }

                if (plane == null)
                {
                    // What sticks out of a plane it was drawn on follows that plane.
                    if (isEnd && spec.Plane?.Name != null)
                    {
                        continue;
                    }

                    free.Add($"{FamilyGeometry.AxisName(faces)} = {at * 304.8:0.##}");
                    continue;
                }

                try
                {
                    Keep(_doc.FamilyCreate.NewAlignment(_planes.ViewFacing(faces == 2 ? 1 : 2), plane.Reference, face.Reference), spec.Name ?? spec.Kind, plane.Name);
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    Notes.Add($"A face of '{spec.Name ?? spec.Kind}' couldn't be locked to '{plane.Name}': {ex.Message}");
                }
            }

            NoteFree(spec, free);
        }

        private void NoteFree(FormSpec spec, List<string> free)
        {
            // A piece with fixed sizes is fine; one that should stretch and doesn't is a mistake in the coordinates.
            if (free.Count > 0 && new FilteredElementCollector(_doc).OfClass(typeof(Dimension)).Cast<Dimension>().Any(IsLabelled))
            {
                Notes.Add($"'{spec.Name ?? spec.Kind}' has faces that aren't on a reference plane, so no size parameter moves them: {string.Join(", ", free)}.");
            }
        }

        private static bool IsLabelled(Dimension dimension)
        {
            try
            {
                return dimension.FamilyLabel != null;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                // Some kinds of dimension take no label.
                return false;
            }
        }

        private void Keep(Dimension alignment, string what, string plane) =>
            _locks.Add((alignment.Id, $"{what} to '{plane}'"));

        /// <summary>
        /// Revit can drop a lock without a word, and the family would then look right only at the sizes it was drawn.
        /// Call it when everything else is done.
        /// </summary>
        public void CheckLocks()
        {
            List<string> lost = _locks.Where(l => _doc.GetElement(l.Id) == null).Select(l => l.What).ToList();
            if (lost.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Revit dropped {lost.Count} of the {_locks.Count} locks that make the geometry follow its planes, so nothing was kept: {string.Join("; ", lost.Take(10))}.");
            }
        }

        private static bool IsDriven(PlanarFace face, FormSpec spec, int axis) =>
            (face.FaceNormal[axis] > 0 ? spec.To : spec.From)?.Parameter != null || spec.From?.Parameter != null && spec.To?.Parameter != null;

        private static bool IsOnSketch(PlanarFace face, GenericForm form, int axis)
        {
            Plane sketch = form is Extrusion extrusion ? extrusion.Sketch.SketchPlane.GetPlane()
                : form is Blend blend ? blend.BottomSketch.SketchPlane.GetPlane() : null;
            return sketch != null && Math.Abs(sketch.Origin[axis] - face.Origin[axis]) < FamilyGeometry.Tolerance;
        }

        private static IEnumerable<PlanarFace> Faces(GenericForm form)
        {
            GeometryElement geometry = form.get_Geometry(new Options { ComputeReferences = true, DetailLevel = ViewDetailLevel.Fine });
            return geometry == null
                ? Enumerable.Empty<PlanarFace>()
                : geometry.OfType<Solid>().SelectMany(s => s.Faces.Cast<Face>()).OfType<PlanarFace>().ToList();
        }

        private void Dress(GenericForm form, FormSpec spec)
        {
            if (!string.IsNullOrWhiteSpace(spec.Material) && !spec.Void)
            {
                Parameter material = form.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
                FamilyParameter parameter = _parameters.TryFind(spec.Material);
                if (parameter != null && FamilyParameters.IsMaterial(parameter))
                {
                    Associate(form, material, parameter.Definition.Name);
                }
                else
                {
                    material.Set(_parameters.FindOrAddMaterial(spec.Material));
                }
            }

            if (!string.IsNullOrWhiteSpace(spec.Subcategory))
            {
                form.Subcategory = Subcategory(spec.Subcategory);
            }

            if (spec.VisibleParameter != null)
            {
                Associate(form, form.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM), spec.VisibleParameter);
            }

            if (spec.HideIn?.Count > 0)
            {
                form.SetVisibility(Visibility(FamilyElementVisibilityType.Model, spec.HideIn));
            }
        }

        private Category Subcategory(string name)
        {
            Category parent = _doc.OwnerFamily.FamilyCategory;
            return parent.SubCategories.Cast<Category>().FirstOrDefault(c => Same(c.Name, name))
                ?? _doc.Settings.Categories.NewSubcategory(parent, name.Trim());
        }

        private static FamilyElementVisibility Visibility(FamilyElementVisibilityType type, List<string> hideIn)
        {
            var visibility = new FamilyElementVisibility(type);
            foreach (string where in hideIn)
            {
                switch (where)
                {
                    case "plan":
                        visibility.IsShownInPlanRCPCut = false;
                        visibility.IsShownInTopBottom = false;
                        break;
                    case "front": visibility.IsShownInFrontBack = false; break;
                    case "side": visibility.IsShownInLeftRight = false; break;
                    case "coarse": visibility.IsShownInCoarse = false; break;
                    case "medium": visibility.IsShownInMedium = false; break;
                    case "fine": visibility.IsShownInFine = false; break;
                    default: throw new ArgumentException($"'{where}' isn't valid in hideIn. Use plan, front, side, coarse, medium or fine.");
                }
            }

            return visibility;
        }

        private void CutWithVoids()
        {
            var together = new CombinableElementArray();
            var added = new HashSet<ElementId>();
            void Add(GenericForm form)
            {
                if (added.Add(form.Id))
                {
                    together.Append(form);
                }
            }

            for (int i = 0; i < _content.Forms.Count; i++)
            {
                FormSpec spec = _content.Forms[i];
                if (!spec.Void)
                {
                    continue;
                }

                List<GenericForm> solids = spec.Cuts?.Count > 0
                    ? spec.Cuts.Select(FindForm).ToList()
                    : new FilteredElementCollector(_doc).OfClass(typeof(GenericForm)).Cast<GenericForm>().Where(f => f.IsSolid).ToList();
                if (solids.Count == 0)
                {
                    throw new ArgumentException($"Form {i + 1} is a void, but there is no solid for it to cut.");
                }

                Add(_forms.Values.ElementAt(i));
                solids.ForEach(Add);
            }

            if (added.Count > 0)
            {
                _doc.CombineElements(together);
                _doc.Regenerate();
            }
        }

        /// <param name="nameOrId">The name given in this request, or the id of a form the family already had.</param>
        private GenericForm FindForm(string nameOrId)
        {
            if (_forms.TryGetValue(nameOrId ?? "", out GenericForm form))
            {
                return form;
            }

            return long.TryParse(nameOrId, out long id) && _doc.GetElement(id.ToRevitElementId()) is GenericForm existing
                ? existing
                : throw new ArgumentException($"There is no form '{nameOrId}'. This request has: {string.Join(", ", _forms.Keys)}.");
        }

        private void AddConnectors()
        {
            var made = new List<ConnectorElement>();
            Each(_content.Connectors, "Connector", (spec, _) => made.Add(AddConnector(spec)));
            Each(_content.Connectors, "Connector", (spec, i) =>
            {
                if (spec.LinkedTo.HasValue)
                {
                    int other = spec.LinkedTo.Value - 1;
                    if (other < 0 || other >= made.Count || other == i)
                    {
                        throw new ArgumentException($"linkedTo must be the position, from 1 to {made.Count}, of another connector.");
                    }

                    made[i].SetLinkedConnectorElement(made[other]);
                }
            });
        }

        private ConnectorElement AddConnector(ConnectorSpec spec)
        {
            if (spec.Direction == null || spec.Diameter == null)
            {
                throw new ArgumentException("A connector needs direction and diameter.");
            }

            if (!Enum.TryParse(spec.System, true, out PipeSystemType system) || system == PipeSystemType.UndefinedSystemType)
            {
                throw new ArgumentException(
                    $"'{spec.System}' is not a system. Use one of: {string.Join(", ", Enum.GetNames(typeof(PipeSystemType)).Where(n => n != nameof(PipeSystemType.UndefinedSystemType)))}.");
            }

            GenericForm form = spec.Form != null ? FindForm(spec.Form)
                : _forms.Values.FirstOrDefault(f => f.IsSolid) ?? throw new ArgumentException("Say in form which form the connector is on.");
            XYZ direction = spec.Direction.ToXyz().Normalize();
            List<PlanarFace> faces = Faces(form).Where(f => f.Reference != null && f.FaceNormal.DotProduct(direction) > 0.9999).ToList();
            if (faces.Count == 0)
            {
                throw new ArgumentException($"'{spec.Form}' has no flat face that looks towards ({direction.X:0.##}, {direction.Y:0.##}, {direction.Z:0.##}).");
            }

            PlanarFace face = spec.At == null
                ? faces.OrderByDescending(f => f.Origin.DotProduct(direction)).First()
                : faces.OrderBy(f => f.Project(spec.At.ToXyz())?.Distance ?? double.MaxValue).ThenBy(f => Middle(f).DistanceTo(spec.At.ToXyz())).First();
            ConnectorElement connector = ConnectorElement.CreatePipeConnector(_doc, system, face.Reference);
            SetDiameter(connector, spec.Diameter);
            SetFlow(connector, spec.Flow);
            if (spec.At != null && connector.Origin.DistanceTo(spec.At.ToXyz()) > 1 / 304.8)
            {
                PointMm origin = PointMm.From(connector.Origin);
                Notes.Add($"A connector goes in the middle of its face, so this one is at ({origin.X}, {origin.Y}, {origin.Z}) and not where you asked. For another place, put a short cylinder there and use its end.");
            }

            return connector;
        }

        private static XYZ Middle(PlanarFace face)
        {
            BoundingBoxUV box = face.GetBoundingBox();
            return face.Evaluate((box.Min + box.Max) / 2);
        }

        private void SetDiameter(ConnectorElement connector, Measure measure)
        {
            double diameter = Length(measure);
            Parameter whole = connector.get_Parameter(BuiltInParameter.CONNECTOR_DIAMETER);
            bool hasDiameter = whole != null && !whole.IsReadOnly;
            if (measure.Parameter == null)
            {
                if (hasDiameter)
                {
                    whole.Set(diameter);
                }
                else
                {
                    connector.get_Parameter(BuiltInParameter.CONNECTOR_RADIUS).Set(diameter / 2);
                }

                return;
            }

            if (hasDiameter)
            {
                Associate(connector, whole, measure.Parameter);
                return;
            }

            // Older connectors only have a radius, so a parameter for half the diameter has to exist.
            string name = measure.Parameter + " / 2";
            FamilyParameter radius = _parameters.TryFind(name)
                ?? _parameters.Add(new ParameterSpec { Name = name, Kind = "length", Instance = _parameters.Find(measure.Parameter).IsInstance });
            if (!radius.IsDeterminedByFormula)
            {
                _manager.SetFormula(radius, $"[{_parameters.Find(measure.Parameter).Definition.Name}] / 2");
            }

            Associate(connector, connector.get_Parameter(BuiltInParameter.CONNECTOR_RADIUS), name);
        }

        private static void SetFlow(ConnectorElement connector, string flow)
        {
            FlowDirectionType direction;
            switch (flow)
            {
                case null:
                case "both": direction = FlowDirectionType.Bidirectional; break;
                case "in": direction = FlowDirectionType.In; break;
                case "out": direction = FlowDirectionType.Out; break;
                default: throw new ArgumentException($"'{flow}' is not a flow. Use in, out or both.");
            }

            Parameter parameter = connector.get_Parameter(BuiltInParameter.RBS_PIPE_FLOW_DIRECTION_PARAM);
            if (parameter != null && !parameter.IsReadOnly)
            {
                parameter.Set((int)direction);
            }
        }

        private void AddLine(LineSpec spec)
        {
            int axis = Is2D || spec.View == "plan" ? 2 : spec.View == "front" ? 1 : spec.View == "side" ? 0
                : throw new ArgumentException($"'{spec.View}' is not a view for lines. Use plan, front or side.");
            List<Curve> curves = spec.Center != null
                ? FamilyGeometry.Circle(spec.Center, Length(spec.Diameter), axis, 0)
                : FamilyGeometry.Path(spec.Points, spec.Closed, axis, 0);
            View view = _planes.ViewFacing(axis);
            SketchPlane sketch = Is2D ? null : OnAxis(axis, 0);
            Category subcategory = string.IsNullOrWhiteSpace(spec.Subcategory) ? null : Subcategory(spec.Subcategory);
            var arcs = new List<Arc>();
            foreach (Curve curve in curves)
            {
                CurveElement line = Is2D
                    ? (CurveElement)_doc.FamilyCreate.NewDetailCurve(view, curve)
                    : _doc.FamilyCreate.NewSymbolicCurve(curve, sketch);
                if (subcategory != null)
                {
                    line.LineStyle = subcategory.GetGraphicsStyle(GraphicsStyleType.Projection);
                }

                if (spec.VisibleParameter != null)
                {
                    Associate(line, line.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM), spec.VisibleParameter);
                }

                if (spec.HideIn?.Count > 0 && line is SymbolicCurve symbolic)
                {
                    symbolic.SetVisibility(Visibility(FamilyElementVisibilityType.ViewSpecific, spec.HideIn));
                }

                _doc.Regenerate();
                LockToPlane(line, axis, view);
                if (line.GeometryCurve is Arc arc)
                {
                    arcs.Add(arc);
                }
            }

            if (spec.Center != null && spec.Diameter.Parameter != null)
            {
                LabelArcs(arcs, axis, spec.Diameter.Parameter);
            }
        }

        private void LockToPlane(CurveElement line, int axis, View view)
        {
            if (!(line.GeometryCurve is Line straight))
            {
                return;
            }

            int along = FamilyGeometry.AxisOf(straight.Direction);
            if (along < 0)
            {
                return;
            }

            int across = 3 - axis - along;
            double at = straight.GetEndPoint(0)[across];
            FamilyPlanes.PlaneInfo plane = _planes.All()
                .Where(p => p.Axis == across && Math.Abs(p.At - at) < FamilyGeometry.Tolerance)
                .OrderByDescending(p => p.IsOrigin)
                .FirstOrDefault();
            if (plane == null)
            {
                return;
            }

            try
            {
                Keep(_doc.FamilyCreate.NewAlignment(view, plane.Reference, straight.Reference), "A line", plane.Name);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                Notes.Add($"A line couldn't be locked to '{plane.Name}': {ex.Message}");
            }
        }

        private void AddRegion(RegionSpec spec)
        {
            if (!Is2D)
            {
                throw new ArgumentException("Filled regions only go in annotation and detail item families.");
            }

            List<FilledRegionType> types = new FilteredElementCollector(_doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>().ToList();
            FilledRegionType type = spec.Type != null ? ModelLookup.Match(types, spec.Type, "filled region type")
                : types.FirstOrDefault() ?? throw new InvalidOperationException("This family has no filled region type. Use another template.");
            List<CurveLoop> loops = (spec.Loops ?? new List<LoopSpec>())
                .Select(l => CurveLoop.Create(FamilyGeometry.Loop(l, 2, 0, l.Diameter == null ? 0 : Length(l.Diameter)).Cast<Curve>().ToList()))
                .ToList();
            FilledRegion.Create(_doc, type.Id, _planes.ViewFacing(2).Id, loops);
        }

        private void AddText(TextSpec spec)
        {
            if (!Is2D)
            {
                throw new ArgumentException("Texts only go in annotation and detail item families.");
            }

            if (string.IsNullOrWhiteSpace(spec.Text) || spec.At == null)
            {
                throw new ArgumentException("A text needs text and at.");
            }

            HorizontalTextAlignment align = HorizontalTextAlignment.Left;
            if (spec.Align != null && !Enum.TryParse(spec.Align, true, out align))
            {
                throw new ArgumentException($"'{spec.Align}' is not an alignment. Use left, center or right.");
            }

            TextNote.Create(
                _doc, _planes.ViewFacing(2).Id, spec.At.ToXyz(), spec.Text, new TextNoteOptions(TextType(spec.Size)) { HorizontalAlignment = align });
        }

        private ElementId TextType(double? size)
        {
            List<TextNoteType> types = new FilteredElementCollector(_doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().ToList();
            TextNoteType first = types.FirstOrDefault() ?? throw new InvalidOperationException("This family has no text type. Use another template.");
            if (!size.HasValue)
            {
                return first.Id;
            }

            double height = size.Value / 304.8;
            TextNoteType match = types.FirstOrDefault(t => Math.Abs(t.get_Parameter(BuiltInParameter.TEXT_SIZE).AsDouble() - height) < 1e-6);
            if (match == null)
            {
                match = (TextNoteType)first.Duplicate($"{size.Value:0.##} mm");
                match.get_Parameter(BuiltInParameter.TEXT_SIZE).Set(height);
            }

            return match.Id;
        }

        /// <summary>Formulas, then the values of every type. Needs an open transaction.</summary>
        /// <param name="onlyThese">Removes the types the template came with, when the request has its own.</param>
        public void SetTypes(bool onlyThese, Action<Action> change)
        {
            var shared = new List<ParameterSpec>();
            change(() =>
            {
                Each(_content.Parameters, "Parameter", (spec, _) =>
                {
                    if (spec.Formula != null)
                    {
                        _manager.SetFormula(_parameters.Find(spec.Name), spec.Formula.Length == 0 ? null : spec.Formula);
                    }
                });

                shared = _content.Parameters.Where(p => p.Value != null && !_parameters.Find(p.Name).IsDeterminedByFormula).ToList();
                foreach (FamilyType type in _manager.Types.Cast<FamilyType>().ToList())
                {
                    _manager.CurrentType = type;
                    shared.ForEach(p => _parameters.Set(_parameters.Find(p.Name), p.Value));
                }
            });

            // One change per type, so that Revit's complaint about its sizes comes with its name.
            Each(_content.Types, "Type", (spec, _) =>
            {
                if (string.IsNullOrWhiteSpace(spec.Name))
                {
                    throw new ArgumentException("A type needs a name.");
                }

                try
                {
                    change(() =>
                    {
                        FamilyType type = _manager.Types.Cast<FamilyType>().FirstOrDefault(t => Same(t.Name, spec.Name));
                        _manager.CurrentType = type ?? _manager.NewType(spec.Name.Trim());
                        shared.ForEach(p => _parameters.Set(_parameters.Find(p.Name), p.Value));
                        foreach (KeyValuePair<string, JToken> value in spec.Values)
                        {
                            _parameters.Set(_parameters.Find(value.Key), value.Value);
                        }

                        _doc.Regenerate();
                    });
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"'{spec.Name}' doesn't work with this geometry, so nothing was kept. {ex.Message}", ex);
                }
            });

            if (onlyThese && _content.Types.Count > 0)
            {
                change(() =>
                {
                    foreach (FamilyType type in _manager.Types.Cast<FamilyType>().Where(t => !_content.Types.Any(s => Same(s.Name, t.Name))).ToList())
                    {
                        _manager.CurrentType = type;
                        _manager.DeleteCurrentType();
                    }
                });
            }
        }
    }
}
