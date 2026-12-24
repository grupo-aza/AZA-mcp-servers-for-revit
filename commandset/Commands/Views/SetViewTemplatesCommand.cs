using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    public sealed class SetViewTemplatesRequest
    {
        public List<ViewTemplateChange> Templates { get; set; }
    }

    public sealed class ViewTemplateChange
    {
        /// <summary>The template to change. To create one, give <see cref="FromViewId"/> instead.</summary>
        public long? TemplateId { get; set; }

        /// <summary>A view, or a template to copy.</summary>
        public long? FromViewId { get; set; }

        public string Name { get; set; }

        /// <summary>The only settings the template controls.</summary>
        public List<string> Controls { get; set; }

        /// <summary>Settings to leave to each view.</summary>
        public List<string> Release { get; set; }

        public List<long> ApplyTo { get; set; }
    }

    /// <summary>Creates view templates and chooses which settings they control.</summary>
    public class SetViewTemplatesCommand : ModelCommand<SetViewTemplatesRequest>
    {
        public override string CommandName => "set_view_templates";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public SetViewTemplatesCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, SetViewTemplatesRequest request)
        {
            CheckCount(request.Templates, "templates", 50);
            List<View> templates = null;
            Change(doc, "Set view templates", () => templates = ForEach(request.Templates, "Template", t => Apply(doc, t)));

            ILookup<ElementId, View> users = new FilteredElementCollector(doc)
                .OfClass(typeof(View)).Cast<View>()
                .Where(v => !v.IsTemplate)
                .ToLookup(v => v.ViewTemplateId);
            return new
            {
                success = true,
                templates = templates.Select(t =>
                {
                    ICollection<ElementId> free = t.GetNonControlledTemplateParameterIds();
                    return new
                    {
                        id = t.Id.GetValue(),
                        name = t.Name,
                        type = t.ViewType.ToString(),
                        controls = t.GetTemplateParameterIds().Where(id => !free.Contains(id)).Select(id => NameOf(t, id)),
                        leavesToEachView = free.Select(id => NameOf(t, id)),
                        views = users[t.Id].Select(v => v.Name)
                    };
                })
            };
        }

        private static View Apply(Document doc, ViewTemplateChange change)
        {
            if (change.TemplateId.HasValue == change.FromViewId.HasValue)
            {
                throw new ArgumentException("Give templateId to change a template, or fromViewId to create one.");
            }

            View template;
            if (change.TemplateId.HasValue)
            {
                template = ModelLookup.Get<View>(doc, change.TemplateId.Value, "a view template");
                if (!template.IsTemplate)
                {
                    throw new ArgumentException($"'{template.Name}' is a view. To make a template from it, give its id as fromViewId.");
                }
            }
            else
            {
                template = Create(doc, ModelLookup.Get<View>(doc, change.FromViewId.Value, "a view"), change.Name);
            }

            if (!string.IsNullOrWhiteSpace(change.Name))
            {
                template.Name = change.Name.Trim();
            }

            ICollection<ElementId> all = template.GetTemplateParameterIds();
            if (change.Controls != null)
            {
                List<ElementId> controlled = change.Controls.SelectMany(n => Find(template, all, n)).ToList();
                template.SetNonControlledTemplateParameterIds(all.Where(id => !controlled.Contains(id)).ToList());
            }

            if (change.Release?.Count > 0)
            {
                template.SetNonControlledTemplateParameterIds(
                    template.GetNonControlledTemplateParameterIds().Concat(change.Release.SelectMany(n => Find(template, all, n))).Distinct().ToList());
            }

            foreach (long viewId in change.ApplyTo ?? new List<long>())
            {
                ViewSettings.ApplyTemplate(doc, ModelLookup.Get<View>(doc, viewId, "a view"), template.Id.GetValue());
            }

            return template;
        }

        private static View Create(Document doc, View source, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("A new template needs a name.");
            }

            if (source.IsTemplate)
            {
                return (View)doc.GetElement(source.Duplicate(ViewDuplicateOption.Duplicate));
            }

            return source.IsViewValidForTemplateCreation()
                ? source.CreateViewTemplate()
                : throw new ArgumentException($"Revit can't make a template from '{source.Name}' ({source.ViewType}).");
        }

        private static IEnumerable<ElementId> Find(View template, ICollection<ElementId> all, string name)
        {
            string wanted = (name ?? "").Trim();
            ElementId found = all.FirstOrDefault(id => string.Equals(NameOf(template, id), wanted, StringComparison.CurrentCultureIgnoreCase)
                                                       || (id.GetValue() < 0 && ((BuiltInParameter)id.GetIntValue()).ToString() == wanted))
                              ?? throw new ArgumentException(
                                  $"'{template.Name}' has no setting '{wanted}'. It has: {string.Join("; ", all.Select(id => NameOf(template, id)))}.");
            return IsScale(found) ? all.Where(IsScale) : new[] { found };
        }

        /// <summary>The scale is two settings, the list and the value. Views only follow the template when both are controlled.</summary>
        private static bool IsScale(ElementId id)
        {
            var parameter = (BuiltInParameter)(id.GetValue() < 0 ? id.GetIntValue() : 0);
            return parameter == BuiltInParameter.VIEW_SCALE
                   || parameter == BuiltInParameter.VIEW_SCALE_PULLDOWN_METRIC
                   || parameter == BuiltInParameter.VIEW_SCALE_PULLDOWN_IMPERIAL;
        }

        private static string NameOf(View template, ElementId id) => ViewFilterRules.NameOf(template.Document, id);
    }
}
