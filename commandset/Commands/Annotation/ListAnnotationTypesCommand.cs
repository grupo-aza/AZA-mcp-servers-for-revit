using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Annotation
{
    public sealed class ListAnnotationTypesRequest
    {
        public List<string> Include { get; set; }
        public string Search { get; set; }
        public int Limit { get; set; } = 100;
        public int StartIndex { get; set; }
    }

    /// <summary>Lists the styles and types the annotation tools take.</summary>
    public class ListAnnotationTypesCommand : ModelCommand<ListAnnotationTypesRequest>
    {
        private static readonly List<string> Parts = new List<string> { "text", "lineStyles", "filledRegions", "tags", "dimensions" };

        public override string CommandName => "list_annotation_types";

        public ListAnnotationTypesCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, ListAnnotationTypesRequest request)
        {
            var result = new Dictionary<string, object>();
            foreach (string part in request.Include?.Count > 0 ? request.Include : Parts)
            {
                List<Item> items = List(doc, part)
                    .Where(i => string.IsNullOrWhiteSpace(request.Search) || Contains(i.Name, request.Search) || Contains(i.For, request.Search))
                    .OrderBy(i => i.For).ThenBy(i => i.Name)
                    .ToList();
                var page = new Page<Item>(items, request.StartIndex, request.Limit);
                result[part] = new { total = page.Total, nextStart = page.NextStart, items = page.Items };
            }

            return result;
        }

        private sealed class Item
        {
            [Newtonsoft.Json.JsonProperty("id")]
            public long Id { get; set; }

            [Newtonsoft.Json.JsonProperty("name")]
            public string Name { get; set; }

            /// <summary>The category a tag is for, or the kind of dimension.</summary>
            [Newtonsoft.Json.JsonProperty("for", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
            public string For { get; set; }

            /// <summary>Text height in mm on paper.</summary>
            [Newtonsoft.Json.JsonProperty("textSize", NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
            public double? TextSize { get; set; }
        }

        private static bool Contains(string text, string search) =>
            text?.IndexOf(search.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0;

        private static IEnumerable<Item> List(Document doc, string part)
        {
            switch (part)
            {
                case "text":
                    return All<TextNoteType>(doc).Select(t => new Item
                    {
                        Id = t.Id.GetValue(),
                        Name = t.Name,
                        TextSize = SizeOf(t)
                    });
                case "lineStyles":
                    return DetailLines.Styles(doc).Select(s => new Item { Id = s.Id.GetValue(), Name = s.GraphicsStyleCategory.Name });
                case "filledRegions":
                    return All<FilledRegionType>(doc).Select(t => new Item { Id = t.Id.GetValue(), Name = t.Name });
                case "tags":
                    return All<FamilySymbol>(doc)
                        .Where(t => t.Category != null && ((BuiltInCategory)t.Category.Id.GetIntValue()).ToString().EndsWith("Tags"))
                        .Select(t => new Item { Id = t.Id.GetValue(), Name = $"{t.FamilyName}: {t.Name}", For = t.Category.Name });
                case "dimensions":
                    return All<DimensionType>(doc)
                        .Where(t => !string.IsNullOrEmpty(t.Name))
                        .Select(t => new Item { Id = t.Id.GetValue(), Name = t.Name, For = t.StyleType.ToString(), TextSize = SizeOf(t) });
                default:
                    throw new ArgumentException($"'{part}' can't be listed. Use {string.Join(", ", Parts)}.");
            }
        }

        private static double? SizeOf(ElementType type)
        {
            Parameter size = type.get_Parameter(BuiltInParameter.TEXT_SIZE);
            return size == null ? (double?)null : Math.Round(UnitConversion.ToMillimeters(size.AsDouble()), 2);
        }

        private static IEnumerable<T> All<T>(Document doc) where T : Element =>
            new FilteredElementCollector(doc).OfClass(typeof(T)).Cast<T>();
    }
}
