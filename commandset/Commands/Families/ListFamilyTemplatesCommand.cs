using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Services.Families;

namespace RevitMCPCommandSet.Commands.Families
{
    public sealed class ListFamilyTemplatesRequest
    {
        public string Search { get; set; }
    }

    public class ListFamilyTemplatesCommand : ModelCommand<ListFamilyTemplatesRequest>
    {
        public override string CommandName => "list_family_templates";

        public ListFamilyTemplatesCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, ListFamilyTemplatesRequest request)
        {
            List<string> names = FamilyTemplates.Names(app.Application);
            List<string> found = names
                .Where(n => string.IsNullOrWhiteSpace(request.Search) || n.IndexOf(request.Search.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0)
                .ToList();
            return new { success = true, folder = FamilyTemplates.Folder(app.Application), total = names.Count, templates = found };
        }
    }
}
