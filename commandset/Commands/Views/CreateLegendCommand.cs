using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    public sealed class CreateLegendRequest
    {
        public string Name { get; set; }

        /// <summary>The legend to start from. Revit's API can only copy legends.</summary>
        public long? SourceLegendId { get; set; }

        public bool KeepContent { get; set; }
        public int? Scale { get; set; }
        public List<LegendItem> Items { get; set; }
        public long? TextTypeId { get; set; }

        /// <summary>Space between rows, and between a drawing and its text, in mm on paper.</summary>
        public double Spacing { get; set; } = 8;
    }

    public sealed class LegendItem
    {
        /// <summary>The type to draw. Without it, the row only has text.</summary>
        public long? TypeId { get; set; }

        public string View { get; set; }

        /// <summary>How long a wall, or another type drawn along a line, is. In mm.</summary>
        public double? Length { get; set; }

        public string Text { get; set; }
    }

    /// <summary>Creates a legend with one row for each type: its drawing and a text.</summary>
    public class CreateLegendCommand : ModelCommand<CreateLegendRequest>
    {
        // What the "View Direction" of a legend component holds, which the API has no names for.
        private static readonly Dictionary<string, int> Directions = new Dictionary<string, int>
        {
            ["left"] = -10, ["right"] = -9, ["floorPlan"] = -8, ["front"] = -7, ["back"] = -6, ["section"] = -5, ["ceilingPlan"] = -4
        };

        public override string CommandName => "create_legend";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateLegendCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateLegendRequest request)
        {
            List<LegendItem> items = request.Items ?? new List<LegendItem>();
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                throw new ArgumentException("The legend needs a name.");
            }

            View source = Source(doc, request.SourceLegendId);
            Element sample = items.Any(i => i.TypeId.HasValue) ? Sample(doc) : null;
            View legend = null;
            double bottom = 0;
            Change(doc, "Create legend", () =>
            {
                legend = (View)doc.GetElement(source.Duplicate(request.KeepContent ? ViewDuplicateOption.WithDetailing : ViewDuplicateOption.Duplicate));
                legend.Name = request.Name.Trim();
                legend.Scale = request.Scale ?? legend.Scale;
                if (!request.KeepContent)
                {
                    Clear(doc, legend);
                }

                bottom = Draw(doc, legend, sample, items, request);
            });

            return new
            {
                success = true,
                legend = new { id = legend.Id.GetValue(), name = legend.Name, scale = legend.Scale, copiedFrom = source.Name },
                items = items.Count,
                lowestPoint = Math.Round(UnitConversion.ToMillimeters(bottom), 1)
            };
        }

        private static View Source(Document doc, long? id)
        {
            if (id.HasValue)
            {
                var given = ModelLookup.Get<View>(doc, id.Value, "a legend");
                return given.ViewType == ViewType.Legend && !given.IsTemplate ? given : throw new ArgumentException($"'{given.Name}' is not a legend.");
            }

            return new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                       .FirstOrDefault(v => v.ViewType == ViewType.Legend && !v.IsTemplate)
                   ?? throw new InvalidOperationException(
                       "This model has no legend, and Revit doesn't let a program create the first one. " +
                       "Ask the user to create an empty one in View > Legends > Legend, and call this again.");
        }

        private static Element Sample(Document doc) =>
            new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_LegendComponents)
                .WhereElementIsNotElementType()
                .FirstOrDefault(e => doc.GetElement(e.OwnerViewId) is View)
            ?? throw new InvalidOperationException(
                "To draw types, Revit needs one legend component to copy, and no legend in this model has any. " +
                "Ask the user to drag any type from the Project Browser into a legend, and call this again. Rows with text only don't need it.");

        private static void Clear(Document doc, View legend)
        {
            List<ElementId> content = new FilteredElementCollector(doc)
                .WhereElementIsNotElementType()
                .WherePasses(new ElementOwnerViewFilter(legend.Id))
                .Where(e => e.Category != null && e.ViewSpecific)
                .Select(e => e.Id)
                .ToList();
            if (content.Count > 0)
            {
                doc.Delete(content);
            }
        }

        /// <returns>The lowest point drawn.</returns>
        private static double Draw(Document doc, View legend, Element sample, List<LegendItem> items, CreateLegendRequest request)
        {
            double gap = request.Spacing / 304.8 * legend.Scale;
            double top = request.KeepContent ? Lowest(doc, legend) - gap : 0;
            List<Element> drawings = ForEach(items, "Item", item => item.TypeId.HasValue ? Component(doc, legend, sample, item) : null);
            doc.Regenerate();

            List<BoundingBoxXYZ> boxes = drawings.Select(d => d?.get_BoundingBox(legend)).ToList();
            double widest = boxes.Where(b => b != null).Select(b => b.Max.X - b.Min.X).DefaultIfEmpty(0).Max();
            ElementId textType = request.TextTypeId.HasValue
                ? ModelLookup.Get<TextNoteType>(doc, request.TextTypeId.Value, "a text type").Id
                : doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType);
            for (int i = 0; i < items.Count; i++)
            {
                TextNote note = string.IsNullOrWhiteSpace(items[i].Text)
                    ? null
                    : TextNote.Create(doc, legend.Id, new XYZ(widest > 0 ? widest + gap : 0, top, 0),
                        items[i].Text.Replace("\r\n", "\r").Replace('\n', '\r'), textType);
                doc.Regenerate();
                BoundingBoxXYZ text = note?.get_BoundingBox(legend);
                double height = Math.Max(HeightOf(boxes[i]), HeightOf(text));

                // Each one centered in its row.
                if (boxes[i] != null)
                {
                    ElementTransformUtils.MoveElement(doc, drawings[i].Id, new XYZ(-boxes[i].Min.X, top - height / 2 - MiddleOf(boxes[i]), 0));
                }

                if (text != null)
                {
                    ElementTransformUtils.MoveElement(doc, note.Id, new XYZ(0, top - height / 2 - MiddleOf(text), 0));
                }

                top -= height + gap;
            }

            return top + gap;
        }

        private static double HeightOf(BoundingBoxXYZ box) => box == null ? 0 : box.Max.Y - box.Min.Y;

        private static double MiddleOf(BoundingBoxXYZ box) => (box.Min.Y + box.Max.Y) / 2;

        private static double Lowest(Document doc, View legend) =>
            new FilteredElementCollector(doc, legend.Id)
                .Select(e => e.get_BoundingBox(legend))
                .Where(b => b != null)
                .Select(b => b.Min.Y)
                .DefaultIfEmpty(0)
                .Min();

        private static Element Component(Document doc, View legend, Element sample, LegendItem item)
        {
            var type = ModelLookup.Get<ElementType>(doc, item.TypeId.Value, "a type");
            if (!Directions.TryGetValue(item.View ?? "floorPlan", out int direction))
            {
                throw new ArgumentException($"'{item.View}' is not a view of a type. Use {string.Join(", ", Directions.Keys)}.");
            }

            ElementId id = ElementTransformUtils.CopyElements(
                (View)doc.GetElement(sample.OwnerViewId), new[] { sample.Id }, legend, Transform.Identity, new CopyPasteOptions()).First();
            Element component = doc.GetElement(id);
            try
            {
                component.get_Parameter(BuiltInParameter.LEGEND_COMPONENT).Set(type.Id);
                component.get_Parameter(BuiltInParameter.LEGEND_COMPONENT_VIEW).Set(direction);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                throw new ArgumentException($"Revit can't draw '{type.Name}' in a legend: {ex.Message}");
            }

            Parameter length = component.get_Parameter(BuiltInParameter.LEGEND_COMPONENT_LENGTH);
            if (item.Length.HasValue && length?.IsReadOnly == false)
            {
                length.Set(item.Length.Value / 304.8);
            }

            return component;
        }
    }
}
