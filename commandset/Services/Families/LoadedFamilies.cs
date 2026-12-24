using Autodesk.Revit.DB;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Services.Families
{
    /// <summary>Families that are in a project.</summary>
    internal static class LoadedFamilies
    {
        public static Family Find(Document doc, string name) => All(doc)
            .FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.CurrentCultureIgnoreCase));

        public static List<Family> All(Document doc) => new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().ToList();

        /// <param name="nameOrId">When it isn't found, the error lists the ones with similar names.</param>
        public static Family Get(Document doc, string nameOrId)
        {
            List<Family> all = All(doc);
            List<Family> similar = all
                .Where(f => f.Id.GetValue().ToString() == nameOrId || f.Name.IndexOf(nameOrId ?? "", StringComparison.CurrentCultureIgnoreCase) >= 0)
                .ToList();
            Family family = ModelLookup.Match(similar.Count > 0 ? similar : all, nameOrId, "family");
            return family.IsEditable && !family.IsInPlace
                ? family
                : throw new ArgumentException($"Revit doesn't allow editing the family '{family.Name}': it is {(family.IsInPlace ? "an in-place family" : "one of its built-in families")}.");
        }

        public static object Describe(Document doc, Family family, string status) => new
        {
            id = family.Id.GetValue(),
            name = family.Name,
            category = family.FamilyCategory?.Name,
            status,
            types = family.GetFamilySymbolIds().Select(id => new { id = id.GetValue(), name = doc.GetElement(id).Name }).ToList()
        };
    }

    internal sealed class FamilyLoadOptions : IFamilyLoadOptions
    {
        private readonly bool _update;
        private readonly bool _overwriteValues;

        /// <param name="update">Replace a family that is already in the project.</param>
        /// <param name="overwriteValues">Also give its types the values in the file.</param>
        public FamilyLoadOptions(bool update, bool overwriteValues)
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
