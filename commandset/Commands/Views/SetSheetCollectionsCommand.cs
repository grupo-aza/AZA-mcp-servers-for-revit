using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    public sealed class SetSheetCollectionsRequest
    {
        public List<SheetCollectionChange> Collections { get; set; }

        /// <summary>Sheets to leave in no collection.</summary>
        public List<long> TakeOut { get; set; }
    }

    public sealed class SheetCollectionChange
    {
        /// <summary>Name or id. A name that doesn't exist makes a new collection.</summary>
        public string Collection { get; set; }

        public string NewName { get; set; }
        public List<long> SheetIds { get; set; }
    }

    /// <summary>Creates and renames sheet collections, and moves sheets between them.</summary>
    public class SetSheetCollectionsCommand : ModelCommand<SetSheetCollectionsRequest>
    {
        public override string CommandName => "set_sheet_collections";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public SetSheetCollectionsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, SetSheetCollectionsRequest request)
        {
#if REVIT2025_OR_GREATER
            List<SheetCollectionChange> changes = request.Collections ?? new List<SheetCollectionChange>();
            List<ViewSheet> takeOut = (request.TakeOut ?? new List<long>()).Select(id => ModelLookup.Get<ViewSheet>(doc, id, "a sheet")).ToList();
            if (changes.Count == 0 && takeOut.Count == 0)
            {
                throw new ArgumentException("Give collections, takeOut or both.");
            }

            Change(doc, "Set sheet collections", () =>
            {
                foreach (ViewSheet sheet in takeOut)
                {
                    sheet.SheetCollectionId = ElementId.InvalidElementId;
                    SheetCollections.CheckNumber(sheet);
                }

                ForEach(changes, "Collection", change => Apply(doc, change));
            });

            ILookup<ElementId, ViewSheet> sheets = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
                .Where(s => !s.IsTemplate)
                .ToLookup(s => s.SheetCollectionId);
            return new
            {
                success = true,
                collections = SheetCollections.All(doc).Select(c => new
                {
                    id = c.Id.GetValue(),
                    name = c.Name,
                    sheets = sheets[c.Id].OrderBy(s => s.SheetNumber).Select(s => new { id = s.Id.GetValue(), number = s.SheetNumber, name = s.Name })
                }),
                sheetsInNoCollection = sheets[ElementId.InvalidElementId].Count()
            };
#else
            throw SheetCollections.Unsupported();
#endif
        }

#if REVIT2025_OR_GREATER
        private static SheetCollection Apply(Document doc, SheetCollectionChange change)
        {
            string wanted = (change.Collection ?? "").Trim();
            if (wanted.Length == 0)
            {
                throw new ArgumentException("Give the collection's name.");
            }

            List<SheetCollection> all = SheetCollections.All(doc);
            SheetCollection collection =
                all.Any(c => c.Id.GetValue().ToString() == wanted || string.Equals(c.Name, wanted, StringComparison.CurrentCultureIgnoreCase))
                    ? ModelLookup.Match(all, wanted, "sheet collection")
                    : string.IsNullOrWhiteSpace(change.NewName)
                        ? SheetCollection.Create(doc, wanted)
                        : throw new ArgumentException($"There is no collection '{wanted}' to rename. Collections: {ModelLookup.Describe(all)}.");
            if (!string.IsNullOrWhiteSpace(change.NewName))
            {
                collection.Name = change.NewName.Trim();
            }

            foreach (long id in change.SheetIds ?? new List<long>())
            {
                var sheet = ModelLookup.Get<ViewSheet>(doc, id, "a sheet");
                sheet.SheetCollectionId = collection.Id;
                SheetCollections.CheckNumber(sheet);
            }

            return collection;
        }
#endif
    }
}
