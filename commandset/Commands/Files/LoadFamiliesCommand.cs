using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Services.Families;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Files
{
    public sealed class LoadFamiliesRequest
    {
        public List<string> Files { get; set; }
        public string IfLoaded { get; set; }
    }

    public class LoadFamiliesCommand : ModelCommand<LoadFamiliesRequest>
    {
        public override string CommandName => "load_families";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public LoadFamiliesCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, LoadFamiliesRequest request)
        {
            CheckCount(request.Files, "files", 100);
            List<object> results = null;
            Change(doc, "Load families", () => results = ForEach(request.Files, "File", file => Load(doc, file, request.IfLoaded)));
            return new { success = true, families = results };
        }

        private static object Load(Document doc, string file, string ifLoaded)
        {
            if (!Path.IsPathRooted(file) || !file.EndsWith(".rfa", StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
            {
                throw new ArgumentException($"'{file}' is not the full path of a family file (.rfa) that exists.");
            }

            string name = Path.GetFileNameWithoutExtension(file);
            Family loaded = LoadedFamilies.Find(doc, name);
            bool update = ifLoaded == "update" || ifLoaded == "updateWithValues";
            if (loaded != null && !update)
            {
                return LoadedFamilies.Describe(doc, loaded, "already loaded, kept as it was");
            }

            if (doc.LoadFamily(file, new FamilyLoadOptions(update, ifLoaded == "updateWithValues"), out Family family) && family != null)
            {
                return LoadedFamilies.Describe(doc, family, loaded == null ? "loaded" : "updated");
            }

            // Revit also answers no when the file is the same as what the project has.
            return loaded != null
                ? LoadedFamilies.Describe(doc, loaded, "already up to date")
                : throw new InvalidOperationException($"Revit couldn't load '{name}'.");
        }
    }
}
