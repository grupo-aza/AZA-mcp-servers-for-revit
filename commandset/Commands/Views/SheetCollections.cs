using Autodesk.Revit.DB;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    /// <summary>Groups of sheets, which Revit has since 2025.</summary>
    internal static class SheetCollections
    {
#if REVIT2025_OR_GREATER
        public static List<SheetCollection> All(Document doc) =>
            new FilteredElementCollector(doc).OfClass(typeof(SheetCollection)).Cast<SheetCollection>().OrderBy(c => c.Name).ToList();
#endif

        public static string NameFor(ViewSheet sheet)
        {
#if REVIT2025_OR_GREATER
            return sheet.Document.GetElement(sheet.SheetCollectionId)?.Name;
#else
            return null;
#endif
        }

        /// <param name="nameOrId">Null or empty takes the sheet out of its collection.</param>
        public static void Put(ViewSheet sheet, string nameOrId)
        {
#if REVIT2025_OR_GREATER
            sheet.SheetCollectionId = string.IsNullOrWhiteSpace(nameOrId)
                ? ElementId.InvalidElementId
                : ModelLookup.Match(All(sheet.Document), nameOrId, "sheet collection").Id;
#else
            throw Unsupported();
#endif
        }

        /// <summary>Revit's window refuses a number that its collection already has, but its API lets it through.</summary>
        public static void CheckNumber(ViewSheet sheet)
        {
#if REVIT2025_OR_GREATER
            ViewSheet same = new FilteredElementCollector(sheet.Document).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
                .FirstOrDefault(s => s.Id != sheet.Id && !s.IsTemplate
                                     && s.SheetCollectionId == sheet.SheetCollectionId && s.SheetNumber == sheet.SheetNumber);
            if (same != null)
            {
                throw new ArgumentException(
                    $"There already is a sheet {sheet.SheetNumber} there: '{same.Name}' ({same.Id.GetValue()}). Change one of the numbers first.");
            }
#endif
        }

        public static InvalidOperationException Unsupported() =>
            new InvalidOperationException("Sheet collections need Revit 2025 or newer. In this version, group sheets by a parameter in the Project Browser.");
    }
}
