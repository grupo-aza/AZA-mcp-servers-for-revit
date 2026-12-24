using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Services.Families;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Families
{
    public sealed class EditFamilyRequest : FamilyMakingRequest
    {
        /// <summary>Name or id.</summary>
        public string Family { get; set; }

        public string NewName { get; set; }
        public bool ReplaceOriginal { get; set; }
        public List<long> RemoveIds { get; set; } = new List<long>();
        public List<string> RemoveParameters { get; set; } = new List<string>();
        public List<string> RemoveTypes { get; set; } = new List<string>();
        public Dictionary<string, string> RenameParameters { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> RenameTypes { get; set; } = new Dictionary<string, string>();
    }

    /// <summary>Changes a copy of a family in the project, or the family itself when asked to.</summary>
    public class EditFamilyCommand : FamilyMakingCommand<EditFamilyRequest>
    {
        public override string CommandName => "edit_family";

        public EditFamilyCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, EditFamilyRequest request)
        {
            Family original = LoadedFamilies.Get(doc, request.Family);
            if (request.ReplaceOriginal == !string.IsNullOrWhiteSpace(request.NewName))
            {
                throw new ArgumentException(
                    "Give newName to keep the original and make a changed copy. Use replaceOriginal instead only if the user asked to change the pieces already in the project.");
            }

            string name = CheckName(request.ReplaceOriginal ? original.Name : request.NewName, "The name");
            if (!request.ReplaceOriginal && !request.OnlyPreview && LoadedFamilies.Find(doc, name) != null)
            {
                throw new InvalidOperationException($"The project already has a family '{name}'. Choose another name.");
            }

            return Make(doc, request, name, false, () => doc.EditFamily(original), family => Prepare(family, request));
        }

        private static void Prepare(Document family, EditFamilyRequest request)
        {
            FamilyManager manager = family.FamilyManager;
            var parameters = new FamilyParameters(family);
            if (request.RemoveIds.Count > 0)
            {
                family.Delete(ModelLookup.Elements(family, request.RemoveIds));
            }

            request.RemoveParameters.ForEach(p => manager.RemoveParameter(parameters.Find(p)));
            foreach (KeyValuePair<string, string> rename in request.RenameParameters)
            {
                manager.RenameParameter(parameters.Find(rename.Key), rename.Value);
            }

            foreach (KeyValuePair<string, string> rename in request.RenameTypes)
            {
                manager.CurrentType = FindType(manager, rename.Key);
                manager.RenameCurrentType(rename.Value);
            }

            foreach (string type in request.RemoveTypes)
            {
                manager.CurrentType = FindType(manager, type);
                manager.DeleteCurrentType();
            }
        }

        private static FamilyType FindType(FamilyManager manager, string name)
        {
            List<FamilyType> types = manager.Types.Cast<FamilyType>().ToList();
            return types.FirstOrDefault(t => string.Equals(t.Name, name?.Trim(), StringComparison.CurrentCultureIgnoreCase))
                ?? throw new ArgumentException($"The family has no type '{name}'. It has: {string.Join(", ", types.Select(t => t.Name))}.");
        }
    }
}
