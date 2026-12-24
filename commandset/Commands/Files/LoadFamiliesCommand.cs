using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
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
            Family loaded = Find(doc, name);
            bool update = ifLoaded == "update" || ifLoaded == "updateWithValues";
            if (loaded != null && !update)
            {
                return Describe(doc, loaded, "already loaded, kept as it was");
            }

            if (doc.LoadFamily(file, new LoadOptions(update, ifLoaded == "updateWithValues"), out Family family) && family != null)
            {
                return Describe(doc, family, loaded == null ? "loaded" : "updated");
            }

            // Revit also answers no when the file is the same as what the project has.
            return loaded != null
                ? Describe(doc, loaded, "already up to date")
                : throw new InvalidOperationException($"Revit couldn't load '{name}'.");
        }

        private static Family Find(Document doc, string name) => new FilteredElementCollector(doc)
            .OfClass(typeof(Family))
            .Cast<Family>()
            .FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.CurrentCultureIgnoreCase));

        private static object Describe(Document doc, Family family, string status) => new
        {
            id = family.Id.GetValue(),
            name = family.Name,
            category = family.FamilyCategory?.Name,
            status,
            types = family.GetFamilySymbolIds().Select(id => new { id = id.GetValue(), name = doc.GetElement(id).Name }).ToList()
        };

        private sealed class LoadOptions : IFamilyLoadOptions
        {
            private readonly bool _update;
            private readonly bool _overwriteValues;

            public LoadOptions(bool update, bool overwriteValues)
            {
                _update = update;
                _overwriteValues = overwriteValues;
            }

            public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues)
            {
                overwriteParameterValues = _overwriteValues;
                return _update;
            }

            public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
            {
                source = _update ? FamilySource.Family : FamilySource.Project;
                overwriteParameterValues = _overwriteValues;
                return true;
            }
        }
    }
}
