using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    public sealed class SetViewPropertiesRequest
    {
        public List<long> ViewIds { get; set; }
        public string Name { get; set; }
        public int? Scale { get; set; }
        public string DetailLevel { get; set; }
        public long? TemplateId { get; set; }
        public bool RemoveTemplate { get; set; }
        public bool? CropActive { get; set; }
        public bool? CropVisible { get; set; }
        public List<string> HideCategories { get; set; }
        public List<string> ShowCategories { get; set; }
    }

    public class SetViewPropertiesCommand : ModelCommand<SetViewPropertiesRequest>
    {
        public override string CommandName => "set_view_properties";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public SetViewPropertiesCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, SetViewPropertiesRequest request)
        {
            CheckCount(request.ViewIds, "viewIds", 200);
            if (request.Name != null && request.ViewIds.Count > 1)
            {
                throw new ArgumentException("Two views can't have the same name, so give name with a single view.");
            }

            if (request.RemoveTemplate && request.TemplateId.HasValue)
            {
                throw new ArgumentException("Give templateId or removeTemplate, not both.");
            }

            List<View> views = request.ViewIds.Distinct().Select(id => ModelLookup.Get<View>(doc, id, "a view")).ToList();
            Change(doc, "Set view properties", () => ForEach(views, "View", view =>
            {
                Apply(doc, view, request);
                return true;
            }));

            return new
            {
                success = true,
                views = views.Select(v => new
                {
                    id = v.Id.GetValue(),
                    name = v.Name,
                    scale = v is ViewSchedule ? (int?)null : v.Scale,
                    detailLevel = v.DetailLevel.ToString(),
                    template = doc.GetElement(v.ViewTemplateId)?.Name
                })
            };
        }

        private static void Apply(Document doc, View view, SetViewPropertiesRequest request)
        {
            if (request.RemoveTemplate)
            {
                view.ViewTemplateId = ElementId.InvalidElementId;
            }

            if (!string.IsNullOrWhiteSpace(request.Name))
            {
                view.Name = request.Name.Trim();
            }

            // A template can lock any of the settings below, so they come before a new one is applied.
            if (request.Scale.HasValue)
            {
                view.Scale = request.Scale.Value;
            }

            if (request.DetailLevel != null)
            {
                view.DetailLevel = (ViewDetailLevel)Enum.Parse(typeof(ViewDetailLevel), request.DetailLevel, true);
            }

            if (request.CropActive.HasValue)
            {
                view.CropBoxActive = request.CropActive.Value;
            }

            if (request.CropVisible.HasValue)
            {
                view.CropBoxVisible = request.CropVisible.Value;
            }

            SetHidden(doc, view, request.HideCategories, true);
            SetHidden(doc, view, request.ShowCategories, false);

            if (request.TemplateId.HasValue)
            {
                ViewSettings.ApplyTemplate(doc, view, request.TemplateId.Value);
            }
        }

        private static void SetHidden(Document doc, View view, List<string> names, bool hidden)
        {
            foreach (string name in names ?? new List<string>())
            {
                Category category = ModelLookup.FindCategory(doc, name);
                if (!view.CanCategoryBeHidden(category.Id))
                {
                    throw new InvalidOperationException(
                        $"The visibility of '{category.Name}' can't be changed in '{view.Name}'" +
                        (view.ViewTemplateId == ElementId.InvalidElementId ? "." : "; its view template may control it."));
                }

                view.SetCategoryHidden(category.Id, hidden);
            }
        }
    }
}
