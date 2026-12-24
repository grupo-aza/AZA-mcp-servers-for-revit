using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Services.Families;

namespace RevitMCPCommandSet.Commands.Families
{
    public sealed class CreateFamilyRequest : FamilyMakingRequest
    {
        public string Name { get; set; }
        public string Template { get; set; }
    }

    public class CreateFamilyCommand : FamilyMakingCommand<CreateFamilyRequest>
    {
        public override string CommandName => "create_family";

        public CreateFamilyCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateFamilyRequest request)
        {
            string name = CheckName(request.Name, "The name");
            if (!request.OnlyPreview && LoadedFamilies.Find(doc, name) != null)
            {
                throw new InvalidOperationException($"The project already has a family '{name}'. Choose another name, or change that one with edit_family.");
            }

            if (request.Types.Count == 0)
            {
                request.Types.Add(new TypeSpec { Name = name });
            }

            string template = FamilyTemplates.Find(app.Application, request.Template);
            return Make(doc, request, name, true, () => app.Application.NewFamilyDocument(template), RemoveInstructions);
        }

        /// <summary>Annotation templates come with a red note that says to delete it before use.</summary>
        private static void RemoveInstructions(Document family)
        {
            if (FamilyBuilder.IsDrawing(family))
            {
                family.Delete(new FilteredElementCollector(family).OfClass(typeof(TextNote))
                    .Where(n => DocumentValidation.CanDeleteElement(family, n.Id)).Select(n => n.Id).ToList());
            }
        }
    }
}
