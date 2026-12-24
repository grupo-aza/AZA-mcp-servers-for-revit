using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Annotation
{
    public sealed class FindOverlappingAnnotationsRequest
    {
        /// <summary>Views or sheets. Without any, the open one.</summary>
        public List<long> ViewIds { get; set; }

        /// <summary>In mm on paper.</summary>
        public double Tolerance { get; set; } = 0.3;

        public int Limit { get; set; } = 100;
    }

    /// <summary>Finds tags, texts, dimension values and views on sheets that cover each other.</summary>
    public class FindOverlappingAnnotationsCommand : ModelCommand<FindOverlappingAnnotationsRequest>
    {
        // Share of the text height that a character takes on average in the narrow fonts used on drawings.
        private const double CharacterWidth = 0.6;

        public override string CommandName => "find_overlapping_annotations";

        public FindOverlappingAnnotationsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, FindOverlappingAnnotationsRequest request)
        {
            List<View> views = request.ViewIds?.Count > 0
                ? request.ViewIds.Distinct().Select(id => ModelLookup.ViewOrOpen(app, doc, id)).ToList()
                : new List<View> { ModelLookup.ViewOrOpen(app, doc, null) };
            CheckCount(views, "viewIds", 50);

            var measured = new Dictionary<ElementId, List<Overlaps.Box>>();
            ModelSession.RunTemporarily(doc, "measure annotations", () =>
            {
                // Revit measures a tag together with its leader, which may cross other annotations.
                var heads = new Dictionary<ElementId, XYZ>();
                Change(doc, "Hide leaders", () => views.ForEach(v => RemoveLeaders(doc, v, heads)));
                foreach (View view in views)
                {
                    measured[view.Id] = Measure(doc, view, heads);
                }
            });

            return new
            {
                views = views.Select(view =>
                {
                    List<Overlaps.Pair> pairs = Overlaps.Find(measured[view.Id], request.Tolerance / 304.8);
                    return new
                    {
                        id = view.Id.GetValue(),
                        name = view.Name,
                        annotations = measured[view.Id].Select(b => b.Owner).Distinct().Count(),
                        overlaps = pairs.Count,
                        pairs = pairs.Take(request.Limit).Select(p => new
                        {
                            first = Describe(doc, p.First.Owner),
                            second = Describe(doc, p.Second.Owner),
                            width = Math.Round(UnitConversion.ToMillimeters(p.Width), 1),
                            height = Math.Round(UnitConversion.ToMillimeters(p.Height), 1)
                        })
                    };
                }).ToList(),
                note = "width and height are the size of the part they share, in mm on paper. Dimension values are estimated from the size and length of their text."
            };
        }

        private static IEnumerable<Element> Annotations(Document doc, View view) =>
            new FilteredElementCollector(doc, view.Id)
                .WhereElementIsNotElementType()
                .Where(e => e is IndependentTag || e is SpatialElementTag || e is TextNote || e is Dimension
                            || e is Viewport || (e is ScheduleSheetInstance s && !s.IsTitleblockRevisionSchedule));

        /// <param name="heads">Gets where the tags were. Without its leader, a tag may have to go back to its element.</param>
        private static void RemoveLeaders(Document doc, View view, Dictionary<ElementId, XYZ> heads)
        {
            foreach (Element element in Annotations(doc, view).ToList())
            {
                if (element.Pinned)
                {
                    element.Pinned = false;
                }

                switch (element)
                {
                    case IndependentTag tag when tag.HasLeader:
                        heads[tag.Id] = tag.TagHeadPosition;
                        tag.HasLeader = false;
                        break;
                    case SpatialElementTag tag when tag.HasLeader:
                        heads[tag.Id] = tag.TagHeadPosition;
                        tag.HasLeader = false;
                        break;
                    case TextNote note when note.LeaderCount > 0:
                        note.RemoveLeaders();
                        break;
                }
            }
        }

        private static List<Overlaps.Box> Measure(Document doc, View view, Dictionary<ElementId, XYZ> heads)
        {
            var boxes = new List<Overlaps.Box>();
            double scale = view is ViewSheet ? 1 : view.Scale;
            foreach (Element element in Annotations(doc, view))
            {
                if (element is Dimension dimension)
                {
                    boxes.AddRange(Values(dimension, view, scale));
                    continue;
                }

                IEnumerable<XYZ> corners;
                if (element is Viewport port)
                {
                    Outline outline = port.GetBoxOutline();
                    corners = new[] { outline.MinimumPoint, outline.MaximumPoint };
                }
                else
                {
                    BoundingBoxXYZ box = element.get_BoundingBox(view);
                    if (box == null)
                    {
                        continue;
                    }

                    XYZ moved = heads.TryGetValue(element.Id, out XYZ head) ? head - HeadOf(element) : XYZ.Zero;
                    corners = new[] { box.Min + moved, box.Max + moved };
                }

                boxes.Add(OnPaper(element.Id, corners, view, scale));
            }

            return boxes;
        }

        private static XYZ HeadOf(Element tag) =>
            tag is IndependentTag independent ? independent.TagHeadPosition : ((SpatialElementTag)tag).TagHeadPosition;

        /// <summary>One box for each value, because the box Revit gives has the whole dimension, with its lines.</summary>
        private static IEnumerable<Overlaps.Box> Values(Dimension dimension, View view, double scale)
        {
            if (!(dimension.Curve is Line line) || dimension.DimensionType == null)
            {
                yield break;
            }

            double height = dimension.DimensionType.get_Parameter(BuiltInParameter.TEXT_SIZE)?.AsDouble() * scale ?? 0;
            XYZ along = line.Direction;
            XYZ up = view.ViewDirection.CrossProduct(along);

            // Values are written to be read from below or from the right.
            if (up.DotProduct(view.UpDirection) < -1e-6 || (Math.Abs(up.DotProduct(view.UpDirection)) < 1e-6 && up.DotProduct(view.RightDirection) > 0))
            {
                up = -up;
            }

            var values = dimension.NumberOfSegments > 0
                ? dimension.Segments.Cast<DimensionSegment>().Select(s => new { Text = s.ValueOverride + s.ValueString, Place = s.TextPosition })
                : new[] { new { Text = dimension.ValueOverride + dimension.ValueString, Place = dimension.TextPosition } }.AsEnumerable();
            foreach (var value in values.Where(v => v.Place != null && !string.IsNullOrEmpty(v.Text)))
            {
                XYZ half = along * (value.Text.Length * height * CharacterWidth / 2);
                yield return OnPaper(
                    dimension.Id, new[] { value.Place - half, value.Place + half, value.Place - half + up * height, value.Place + half + up * height }, view, scale);
            }
        }

        private static Overlaps.Box OnPaper(ElementId owner, IEnumerable<XYZ> corners, View view, double scale)
        {
            List<double> x = corners.Select(c => c.DotProduct(view.RightDirection) / scale).ToList();
            List<double> y = corners.Select(c => c.DotProduct(view.UpDirection) / scale).ToList();
            return new Overlaps.Box { Owner = owner.GetValue(), Left = x.Min(), Right = x.Max(), Bottom = y.Min(), Top = y.Max() };
        }

        private static object Describe(Document doc, long id)
        {
            Element element = doc.GetElement(id.ToRevitElementId());
            string text = element is IndependentTag tag ? tag.TagText
                : element is SpatialElementTag room ? room.TagText
                : element is TextNote note ? note.Text
                : element is Dimension dimension ? dimension.ValueString
                : element is Viewport port ? doc.GetElement(port.ViewId)?.Name
                : element.Name;
            return new { id, category = element.Category?.Name, text = text?.Trim() };
        }
    }
}
