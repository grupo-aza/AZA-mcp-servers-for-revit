using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    public sealed class CreateViewsRequest
    {
        public List<NewView> Views { get; set; }
    }

    public sealed class NewView
    {
        public string Type { get; set; }
        public string Name { get; set; }
        public string Level { get; set; }
        public long? ViewTypeId { get; set; }
        public long? TemplateId { get; set; }
        public int? Scale { get; set; }

        /// <summary>Left end of a section line, as seen in the section, the place of an elevation mark, or a corner of a callout.</summary>
        public PointMm From { get; set; }

        /// <summary>Right end of a section line, or the opposite corner of a callout.</summary>
        public PointMm To { get; set; }

        public double? Bottom { get; set; }
        public double? Top { get; set; }
        public double? Depth { get; set; }

        /// <summary>Where an elevation looks to: north, south, east or west of the project.</summary>
        public string LooksTo { get; set; }

        /// <summary>Elements a 3D view is cut around.</summary>
        public List<long> AroundElementIds { get; set; }

        public long? SourceViewId { get; set; }
        public string DuplicateMode { get; set; }
    }

    public class CreateViewsCommand : ModelCommand<CreateViewsRequest>
    {
        private const double MarginFeet = 500 / 304.8;

        public override string CommandName => "create_views";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateViewsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateViewsRequest request)
        {
            CheckCount(request.Views, "views", 50);
            List<View> created = null;
            Change(doc, "Create views", () => created = ForEach(request.Views, "View", v => Create(app, doc, v)));
            return new
            {
                success = true,
                views = created.Select(v => new { id = v.Id.GetValue(), name = v.Name, type = v.ViewType.ToString(), scale = v.Scale })
            };
        }

        private static View Create(UIApplication app, Document doc, NewView request)
        {
            View view;
            switch (request.Type)
            {
                case "floorPlan":
                    view = CreatePlan(doc, request, ViewFamily.FloorPlan);
                    break;
                case "ceilingPlan":
                    view = CreatePlan(doc, request, ViewFamily.CeilingPlan);
                    break;
                case "structuralPlan":
                    view = CreatePlan(doc, request, ViewFamily.StructuralPlan);
                    break;
                case "section":
                    view = CreateSection(doc, request);
                    break;
                case "elevation":
                    view = CreateElevation(app, doc, request);
                    break;
                case "3d":
                    view = Create3D(doc, request);
                    break;
                case "drafting":
                    view = ViewDrafting.Create(doc, TypeFor(doc, request, ViewFamily.Drafting));
                    break;
                case "callout":
                    view = CreateCallout(doc, request);
                    break;
                case "duplicate":
                    view = Duplicate(doc, request);
                    break;
                default:
                    throw new ArgumentException($"'{request.Type}' is not a kind of view this tool creates.");
            }

            if (!string.IsNullOrWhiteSpace(request.Name))
            {
                view.Name = request.Name.Trim();
            }

            // Before the template, which may lock the scale.
            if (request.Scale.HasValue)
            {
                view.Scale = request.Scale.Value;
            }

            if (request.TemplateId.HasValue)
            {
                ViewSettings.ApplyTemplate(doc, view, request.TemplateId.Value);
            }

            return view;
        }

        private static ElementId TypeFor(Document doc, NewView request, ViewFamily family)
        {
            if (request.ViewTypeId.HasValue)
            {
                var type = ModelLookup.Get<ViewFamilyType>(doc, request.ViewTypeId.Value, "a view type");
                return type.ViewFamily == family
                    ? type.Id
                    : throw new ArgumentException($"The view type '{type.Name}' is for {type.ViewFamily}, not {family}.");
            }

            ElementId preferred = doc.GetDefaultElementTypeId(DefaultGroup(family));
            if (doc.GetElement(preferred) is ViewFamilyType standard && standard.ViewFamily == family)
            {
                return preferred;
            }

            return new FilteredElementCollector(doc)
                       .OfClass(typeof(ViewFamilyType))
                       .Cast<ViewFamilyType>()
                       .FirstOrDefault(t => t.ViewFamily == family)?.Id
                   ?? throw new InvalidOperationException($"This model has no view type for {family}.");
        }

        private static ElementTypeGroup DefaultGroup(ViewFamily family)
        {
            switch (family)
            {
                case ViewFamily.FloorPlan: return ElementTypeGroup.ViewTypeFloorPlan;
                case ViewFamily.CeilingPlan: return ElementTypeGroup.ViewTypeCeilingPlan;
                case ViewFamily.StructuralPlan: return ElementTypeGroup.ViewTypeStructuralPlan;
                case ViewFamily.Section: return ElementTypeGroup.ViewTypeSection;
                case ViewFamily.Elevation: return ElementTypeGroup.ViewTypeElevation;
                case ViewFamily.ThreeDimensional: return ElementTypeGroup.ViewType3D;
                case ViewFamily.Detail: return ElementTypeGroup.ViewTypeDetailView;
                default: return ElementTypeGroup.ViewTypeDrafting;
            }
        }

        private static View CreatePlan(Document doc, NewView request, ViewFamily family) => ViewPlan.Create(
            doc,
            TypeFor(doc, request, family),
            ModelLookup.FindLevel(doc, request.Level ?? throw new ArgumentException("A plan needs a level.")).Id);

        private static View CreateSection(Document doc, NewView request)
        {
            if (request.From == null || request.To == null || request.Bottom == null || request.Top == null)
            {
                throw new ArgumentException("A section needs from, to, bottom and top.");
            }

            XYZ from = new PointMm { X = request.From.X, Y = request.From.Y }.ToXyz();
            XYZ to = new PointMm { X = request.To.X, Y = request.To.Y }.ToXyz();
            double height = (request.Top.Value - request.Bottom.Value) / 304.8;
            double depth = (request.Depth ?? 3000) / 304.8;
            double length = from.DistanceTo(to);
            if (length < 0.1 || height < 0.1 || depth < 0.1)
            {
                throw new ArgumentException("The section's length, height and depth must each be more than 30 mm.");
            }

            XYZ right = (to - from).Normalize();
            XYZ look = XYZ.BasisZ.CrossProduct(right);

            // Revit takes BasisZ as the direction the section looks to, so BasisX runs from right to left.
            Transform frame = Transform.Identity;
            frame.Origin = (from + to) / 2 + XYZ.BasisZ * (request.Bottom.Value / 304.8);
            frame.BasisX = -right;
            frame.BasisY = XYZ.BasisZ;
            frame.BasisZ = look;
            ViewSection view = ViewSection.CreateSection(doc, TypeFor(doc, request, ViewFamily.Section), new BoundingBoxXYZ
            {
                Transform = frame,
                Min = new XYZ(-length / 2, 0, 0),
                Max = new XYZ(length / 2, height, depth)
            });
            CheckDirection(view, look);
            return view;
        }

        private static View CreateElevation(UIApplication app, Document doc, NewView request)
        {
            XYZ place = request.From?.ToXyz() ?? throw new ArgumentException("An elevation needs from, the place of its mark.");
            XYZ look = Direction(request.LooksTo);
            ViewPlan plan = app?.ActiveUIDocument?.ActiveGraphicalView as ViewPlan
                            ?? new FilteredElementCollector(doc)
                                .OfClass(typeof(ViewPlan))
                                .Cast<ViewPlan>()
                                .FirstOrDefault(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan)
                            ?? throw new InvalidOperationException("Elevation marks are placed on a floor plan, and this model has none.");

            ElevationMarker marker = ElevationMarker.CreateElevationMarker(
                doc, TypeFor(doc, request, ViewFamily.Elevation), place, request.Scale ?? 50);
            ViewSection view = marker.CreateElevation(doc, plan.Id, 0);
            doc.Regenerate();

            // Which way the mark's first view looks depends on the mark, so turn the mark to the direction asked for.
            double angle = (-view.ViewDirection).AngleOnPlaneTo(look, XYZ.BasisZ);
            if (angle > 1e-6 && 2 * Math.PI - angle > 1e-6)
            {
                ElementTransformUtils.RotateElement(doc, marker.Id, Line.CreateBound(place, place + XYZ.BasisZ), angle);
            }

            CheckDirection(view, look);
            if (request.Depth.HasValue)
            {
                view.get_Parameter(BuiltInParameter.VIEWER_BOUND_OFFSET_FAR)?.Set(request.Depth.Value / 304.8);
            }

            return view;
        }

        private static XYZ Direction(string looksTo)
        {
            switch (looksTo)
            {
                case "north": return XYZ.BasisY;
                case "south": return -XYZ.BasisY;
                case "east": return XYZ.BasisX;
                case "west": return -XYZ.BasisX;
                default: throw new ArgumentException("An elevation needs looksTo: north, south, east or west.");
            }
        }

        private static void CheckDirection(View view, XYZ look)
        {
            view.Document.Regenerate();

            // ViewDirection points at the viewer.
            if (!(-view.ViewDirection).IsAlmostEqualTo(look))
            {
                throw new InvalidOperationException("Revit made the view look in another direction.");
            }
        }

        private static View Create3D(Document doc, NewView request)
        {
            View3D view = View3D.CreateIsometric(doc, TypeFor(doc, request, ViewFamily.ThreeDimensional));
            if (request.AroundElementIds?.Count > 0)
            {
                List<BoundingBoxXYZ> boxes = ModelLookup.Elements(doc, request.AroundElementIds)
                    .Select(id => doc.GetElement(id).get_BoundingBox(null))
                    .Where(b => b != null)
                    .ToList();
                if (boxes.Count == 0)
                {
                    throw new ArgumentException("None of aroundElementIds has a shape in the model.");
                }

                var margin = new XYZ(MarginFeet, MarginFeet, MarginFeet);
                view.SetSectionBox(new BoundingBoxXYZ
                {
                    Min = new XYZ(boxes.Min(b => b.Min.X), boxes.Min(b => b.Min.Y), boxes.Min(b => b.Min.Z)) - margin,
                    Max = new XYZ(boxes.Max(b => b.Max.X), boxes.Max(b => b.Max.Y), boxes.Max(b => b.Max.Z)) + margin
                });
            }

            return view;
        }

        private static View CreateCallout(Document doc, NewView request)
        {
            var parent = ModelLookup.Get<View>(
                doc, request.SourceViewId ?? throw new ArgumentException("A callout needs sourceViewId, the view it is drawn in."), "a view");
            if (request.From == null || request.To == null)
            {
                throw new ArgumentException("A callout needs from and to, two opposite corners of its box.");
            }

            XYZ from = request.From.ToXyz();
            XYZ to = request.To.ToXyz();
            XYZ diagonal = to - from;
            if (Math.Abs(diagonal.DotProduct(parent.RightDirection)) < 0.1 || Math.Abs(diagonal.DotProduct(parent.UpDirection)) < 0.1)
            {
                throw new ArgumentException(
                    $"In '{parent.Name}', this box is less than 30 mm wide or high. In sections and elevations, the corners need z.");
            }

            // Besides details, a callout can be a plan, a section or another kind its parent allows.
            ElementId type = request.ViewTypeId.HasValue
                ? ModelLookup.Get<ViewFamilyType>(doc, request.ViewTypeId.Value, "a view type").Id
                : TypeFor(doc, request, ViewFamily.Detail);
            try
            {
                return ViewSection.CreateCallout(doc, parent.Id, type, from, to);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                throw new ArgumentException($"Revit can't make this callout in '{parent.Name}' ({parent.ViewType}): {ex.Message}");
            }
        }

        private static View Duplicate(Document doc, NewView request)
        {
            var source = ModelLookup.Get<View>(
                doc, request.SourceViewId ?? throw new ArgumentException("A duplicate needs sourceViewId."), "a view");
            ViewDuplicateOption option =
                request.DuplicateMode == "withDetailing" ? ViewDuplicateOption.WithDetailing
                : request.DuplicateMode == "asDependent" ? ViewDuplicateOption.AsDependent
                : ViewDuplicateOption.Duplicate;
            return source.CanViewBeDuplicated(option)
                ? (View)doc.GetElement(source.Duplicate(option))
                : throw new InvalidOperationException($"Revit can't duplicate '{source.Name}' this way ({option}).");
        }
    }
}
