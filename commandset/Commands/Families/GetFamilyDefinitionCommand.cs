using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Services.Families;

namespace RevitMCPCommandSet.Commands.Families
{
    public sealed class GetFamilyDefinitionRequest
    {
        public string Family { get; set; }
        public string Template { get; set; }
        public string File { get; set; }
    }

    /// <summary>Opens a family or template out of sight, describes what is inside and closes it unchanged.</summary>
    public class GetFamilyDefinitionCommand : ModelCommand<GetFamilyDefinitionRequest>
    {
        public override string CommandName => "get_family_definition";

        public GetFamilyDefinitionCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, GetFamilyDefinitionRequest request)
        {
            if (new[] { request.Family, request.Template, request.File }.Count(s => !string.IsNullOrWhiteSpace(s)) != 1)
            {
                throw new ArgumentException("Give one of family, template or file.");
            }

            Document family;
            if (request.Family != null)
            {
                family = doc.EditFamily(LoadedFamilies.Get(doc, request.Family));
            }
            else if (request.Template != null)
            {
                family = app.Application.NewFamilyDocument(FamilyTemplates.Find(app.Application, request.Template));
            }
            else
            {
                string file = request.File.Trim();
                if (!Path.IsPathRooted(file) || !file.EndsWith(".rfa", StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
                {
                    throw new ArgumentException($"'{file}' is not the full path of a family file (.rfa) that exists.");
                }

                if (app.Application.Documents.Cast<Document>().Any(d => string.Equals(d.PathName, file, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException($"The user has {file} open in Revit. Ask them to close it first.");
                }

                family = app.Application.OpenDocumentFile(file);
            }

            try
            {
                return new { success = true, name = family.Title, definition = ToJson(FamilyReport.Describe(family)) };
            }
            finally
            {
                family.Close(false);
            }
        }
    }
}
