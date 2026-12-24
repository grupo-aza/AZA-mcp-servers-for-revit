using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    public sealed class SetViewFiltersRequest
    {
        public List<ViewFilterChange> Filters { get; set; }

        /// <summary>Views and templates to apply the filters to. Without any, the filters are only created or changed.</summary>
        public List<long> ViewIds { get; set; }
    }

    public sealed class ViewFilterChange
    {
        public string Name { get; set; }
        public List<string> Categories { get; set; }
        public List<ViewFilterRule> Rules { get; set; }
        public string Match { get; set; }
        public RgbColor LineColor { get; set; }
        public RgbColor FillColor { get; set; }
        public int? LineWeight { get; set; }
        public int? Transparency { get; set; }
        public bool? Halftone { get; set; }
        public bool? Visible { get; set; }
        public bool Remove { get; set; }
    }

    public sealed class RgbColor
    {
        public byte R { get; set; }
        public byte G { get; set; }
        public byte B { get; set; }

        public Color ToRevit() => new Color(R, G, B);
    }

    /// <summary>Creates or changes view filters and how views show what they catch.</summary>
    public class SetViewFiltersCommand : ModelCommand<SetViewFiltersRequest>
    {
        public override string CommandName => "set_view_filters";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public SetViewFiltersCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, SetViewFiltersRequest request)
        {
            CheckCount(request.Filters, "filters", 50);
            List<View> views = (request.ViewIds ?? new List<long>()).Distinct()
                .Select(id => ModelLookup.Get<View>(doc, id, "a view or view template"))
                .ToList();
            foreach (View view in views)
            {
                CheckOwnsFilters(doc, view);
            }

            List<ParameterFilterElement> filters = null;
            Change(doc, "Set view filters", () => filters = ForEach(request.Filters, "Filter", change =>
            {
                ParameterFilterElement filter = CreateOrChange(doc, change);
                foreach (View view in views)
                {
                    Apply(doc, view, filter, change);
                }

                return filter;
            }));

            return new
            {
                success = true,
                filters = filters.Select(f => new
                {
                    id = f.Id.GetValue(),
                    name = f.Name,
                    categories = f.GetCategories().Select(id => Category.GetCategory(doc, id)?.Name),
                    elementsInModel = Caught(doc, f)
                }),
                views = views.Select(v => new { id = v.Id.GetValue(), name = v.Name, filters = v.GetFilters().Select(id => doc.GetElement(id).Name) })
            };
        }

        private static void CheckOwnsFilters(Document doc, View view)
        {
            if (!view.AreGraphicsOverridesAllowed())
            {
                throw new ArgumentException($"'{view.Name}' ({view.ViewType}) can't have filters.");
            }

            var filters = new ElementId(BuiltInParameter.VIS_GRAPHICS_FILTERS);
            if (doc.GetElement(view.ViewTemplateId) is View template && !template.GetNonControlledTemplateParameterIds().Contains(filters))
            {
                throw new ArgumentException(
                    $"The filters of '{view.Name}' come from its view template '{template.Name}'. Use the template's id, {template.Id.GetValue()}, " +
                    "which changes every view that has it.");
            }
        }

        private static ParameterFilterElement CreateOrChange(Document doc, ViewFilterChange change)
        {
            string name = (change.Name ?? "").Trim();
            ParameterFilterElement filter = new FilteredElementCollector(doc)
                .OfClass(typeof(ParameterFilterElement))
                .Cast<ParameterFilterElement>()
                .FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.CurrentCultureIgnoreCase));
            ICollection<ElementId> categories = change.Categories?.Count > 0
                ? change.Categories.Select(c => ModelLookup.FindCategory(doc, c).Id).Distinct().ToList()
                : filter?.GetCategories()
                  ?? throw new ArgumentException($"There is no filter '{name}'. To create it, give its categories and rules.");

            ICollection<ElementId> allowed = ParameterFilterUtilities.GetAllFilterableCategories();
            ElementId refused = categories.FirstOrDefault(id => !allowed.Contains(id));
            if (refused != null)
            {
                throw new ArgumentException($"Views can't filter '{Category.GetCategory(doc, refused)?.Name}'.");
            }

            ElementFilter rules = change.Rules?.Count > 0
                ? ViewFilterRules.Build(doc, categories, change.Rules, change.Match == "any")
                : null;
            if (filter == null)
            {
                return rules == null
                    ? ParameterFilterElement.Create(doc, name, categories)
                    : ParameterFilterElement.Create(doc, name, categories, rules);
            }

            // Rules may not fit the new categories, nor the new rules the old categories.
            if (rules != null)
            {
                filter.ClearRules();
            }

            if (change.Categories?.Count > 0)
            {
                filter.SetCategories(categories);
            }

            if (rules != null)
            {
                filter.SetElementFilter(rules);
            }

            return filter;
        }

        private static void Apply(Document doc, View view, ParameterFilterElement filter, ViewFilterChange change)
        {
            bool applied = view.IsFilterApplied(filter.Id);
            if (change.Remove)
            {
                if (applied)
                {
                    view.RemoveFilter(filter.Id);
                }

                return;
            }

            if (!applied)
            {
                view.AddFilter(filter.Id);
            }

            OverrideGraphicSettings settings = view.GetFilterOverrides(filter.Id);
            if (change.LineColor != null)
            {
                Color color = change.LineColor.ToRevit();
                settings.SetProjectionLineColor(color).SetCutLineColor(color);
            }

            if (change.FillColor != null)
            {
                Color color = change.FillColor.ToRevit();
                ElementId solid = SolidFill(doc);
                settings.SetSurfaceForegroundPatternId(solid).SetSurfaceForegroundPatternColor(color)
                    .SetCutForegroundPatternId(solid).SetCutForegroundPatternColor(color);
            }

            if (change.LineWeight.HasValue)
            {
                settings.SetProjectionLineWeight(change.LineWeight.Value).SetCutLineWeight(change.LineWeight.Value);
            }

            if (change.Transparency.HasValue)
            {
                settings.SetSurfaceTransparency(change.Transparency.Value);
            }

            if (change.Halftone.HasValue)
            {
                settings.SetHalftone(change.Halftone.Value);
            }

            view.SetFilterOverrides(filter.Id, settings);
            if (change.Visible.HasValue)
            {
                view.SetFilterVisibility(filter.Id, change.Visible.Value);
            }
        }

        private static ElementId SolidFill(Document doc) =>
            new FilteredElementCollector(doc)
                .OfClass(typeof(FillPatternElement))
                .Cast<FillPatternElement>()
                .FirstOrDefault(p => p.GetFillPattern().IsSolidFill)?.Id
            ?? throw new InvalidOperationException("This model has no solid fill pattern.");

        /// <summary>A filter that catches nothing is most often one with a wrong value.</summary>
        private static int Caught(Document doc, ParameterFilterElement filter)
        {
            FilteredElementCollector elements = new FilteredElementCollector(doc)
                .WhereElementIsNotElementType()
                .WherePasses(new ElementMulticategoryFilter(filter.GetCategories()));
            ElementFilter rules = filter.GetElementFilter();
            return (rules == null ? elements : elements.WherePasses(rules)).GetElementCount();
        }
    }
}
