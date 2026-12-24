using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    public sealed class CreateSheetsRequest
    {
        public List<NewSheet> Sheets { get; set; }
    }

    public sealed class NewSheet
    {
        public string Number { get; set; }
        public string Name { get; set; }
        public long? TitleBlockTypeId { get; set; }

        /// <summary>Name or id of a sheet collection.</summary>
        public string Collection { get; set; }
    }

    public class CreateSheetsCommand : ModelCommand<CreateSheetsRequest>
    {
        public override string CommandName => "create_sheets";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateSheetsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateSheetsRequest request)
        {
            CheckCount(request.Sheets, "sheets", 100);
            List<ViewSheet> created = null;
            Change(doc, "Create sheets", () => created = ForEach(request.Sheets, "Sheet", s => Create(doc, s)));
            return new
            {
                success = true,
                sheets = created.Select(s => new
                {
                    id = s.Id.GetValue(),
                    number = s.SheetNumber,
                    name = s.Name,
                    collection = SheetCollections.NameFor(s),
                    titleBlock = new FilteredElementCollector(doc, s.Id).OfCategory(BuiltInCategory.OST_TitleBlocks).FirstOrDefault()?.Name,
                    area = SheetArea.Of(s)
                })
            };
        }

        private static ViewSheet Create(Document doc, NewSheet request)
        {
            ElementId titleBlock = doc.GetDefaultFamilyTypeId(new ElementId(BuiltInCategory.OST_TitleBlocks));
            if (request.TitleBlockTypeId.HasValue)
            {
                var symbol = ModelLookup.Get<FamilySymbol>(doc, request.TitleBlockTypeId.Value, "a title block type");
                titleBlock = symbol.Category?.Id.GetIntValue() == (int)BuiltInCategory.OST_TitleBlocks
                    ? symbol.Id
                    : throw new ArgumentException($"'{symbol.Name}' is not a title block type.");
            }

            if (!(doc.GetElement(titleBlock) is FamilySymbol type))
            {
                throw new InvalidOperationException(
                    "The model has no default title block. Give titleBlockTypeId, from list_views with include titleBlocks, or ask the user to load one.");
            }

            if (!type.IsActive)
            {
                type.Activate();
            }

            ViewSheet sheet = ViewSheet.Create(doc, type.Id);

            // Before the number, which only has to be unique in the collection.
            if (!string.IsNullOrWhiteSpace(request.Collection))
            {
                SheetCollections.Put(sheet, request.Collection);
            }

            if (!string.IsNullOrWhiteSpace(request.Number))
            {
                sheet.SheetNumber = request.Number.Trim();
            }

            SheetCollections.CheckNumber(sheet);

            if (!string.IsNullOrWhiteSpace(request.Name))
            {
                sheet.Name = request.Name.Trim();
            }

            return sheet;
        }
    }

    /// <summary>A rectangle on a sheet, in mm.</summary>
    public sealed class SheetArea
    {
        public double Left { get; set; }
        public double Bottom { get; set; }
        public double Right { get; set; }
        public double Top { get; set; }

        /// <summary>The space the title block takes up.</summary>
        public static SheetArea Of(ViewSheet sheet)
        {
            BoundingBoxXYZ block = new FilteredElementCollector(sheet.Document, sheet.Id)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .FirstOrDefault()?.get_BoundingBox(sheet);
            return block == null ? null : From(block.Min, block.Max);
        }

        public static SheetArea From(XYZ min, XYZ max)
        {
            PointMm low = PointMm.From(min);
            PointMm high = PointMm.From(max);
            return new SheetArea { Left = low.X, Bottom = low.Y, Right = high.X, Top = high.Y };
        }

        public bool Contains(SheetArea other) =>
            other.Left >= Left && other.Bottom >= Bottom && other.Right <= Right && other.Top <= Top;
    }
}
