using Autodesk.Revit.DB;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    internal static class ViewSettings
    {
        public static void ApplyTemplate(Document doc, View view, long templateId)
        {
            var template = ModelLookup.Get<View>(doc, templateId, "a view template");
            if (!template.IsTemplate || !view.IsValidViewTemplate(template.Id))
            {
                throw new ArgumentException($"'{template.Name}' can't be the template of '{view.Name}'.");
            }

            view.ViewTemplateId = template.Id;
        }
    }
}
