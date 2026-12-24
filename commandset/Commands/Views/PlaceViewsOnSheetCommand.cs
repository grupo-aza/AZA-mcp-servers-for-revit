using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    public sealed class PlaceViewsOnSheetRequest
    {
        public long SheetId { get; set; }
        public List<ViewPlacement> Views { get; set; }
    }

    public sealed class ViewPlacement
    {
        public long ViewId { get; set; }

        /// <summary>The middle of a view, or the top left corner of a schedule.</summary>
        public double? X { get; set; }

        public double? Y { get; set; }
    }

    /// <summary>Puts views and schedules on a sheet, or moves the ones already on it.</summary>
    public class PlaceViewsOnSheetCommand : ModelCommand<PlaceViewsOnSheetRequest>
    {
        public override string CommandName => "place_views_on_sheet";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public PlaceViewsOnSheetCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, PlaceViewsOnSheetRequest request)
        {
            CheckCount(request.Views, "views", 50);
            var sheet = ModelLookup.Get<ViewSheet>(doc, request.SheetId, "a sheet");
            SheetArea paper = SheetArea.Of(sheet);
            List<Element> placed = null;
            Change(doc, "Place views on sheet", () => placed = ForEach(request.Views, "View", v => Place(doc, sheet, paper, v)));

            return new
            {
                success = true,
                sheet = new { id = sheet.Id.GetValue(), number = sheet.SheetNumber, name = sheet.Name, area = paper },
                views = placed.Select((element, i) =>
                {
                    SheetArea area = AreaOf(element, sheet);
                    return new
                    {
                        viewId = request.Views[i].ViewId,
                        placedId = element.Id.GetValue(),
                        area,
                        fitsOnSheet = paper == null || area == null ? (bool?)null : paper.Contains(area)
                    };
                })
            };
        }

        private static Element Place(Document doc, ViewSheet sheet, SheetArea paper, ViewPlacement request)
        {
            var view = ModelLookup.Get<View>(doc, request.ViewId, "a view");
            if (request.X.HasValue != request.Y.HasValue)
            {
                throw new ArgumentException("Give both x and y, or neither to use the middle of the sheet.");
            }

            XYZ point = new PointMm
            {
                X = request.X ?? (paper == null ? 0 : (paper.Left + paper.Right) / 2),
                Y = request.Y ?? (paper == null ? 0 : (paper.Bottom + paper.Top) / 2)
            }.ToXyz();

            if (view is ViewSchedule)
            {
                return ScheduleSheetInstance.Create(doc, sheet.Id, view.Id, point);
            }

            Viewport existing = sheet.GetAllViewports().Select(id => (Viewport)doc.GetElement(id)).FirstOrDefault(p => p.ViewId == view.Id);
            if (existing != null)
            {
                existing.SetBoxCenter(point);
                return existing;
            }

            if (!Viewport.CanAddViewToSheet(doc, sheet.Id, view.Id))
            {
                Viewport other = new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>().FirstOrDefault(p => p.ViewId == view.Id);
                throw new InvalidOperationException(other != null && doc.GetElement(other.SheetId) is ViewSheet owner
                    ? $"'{view.Name}' is already on sheet {owner.SheetNumber}, and a view goes on one sheet only. Duplicate it with create_views."
                    : $"Revit can't put '{view.Name}' ({view.ViewType}) on a sheet.");
            }

            return Viewport.Create(doc, sheet.Id, view.Id, point);
        }

        private static SheetArea AreaOf(Element placed, ViewSheet sheet)
        {
            if (placed is Viewport port)
            {
                Outline box = port.GetBoxOutline();
                return SheetArea.From(box.MinimumPoint, box.MaximumPoint);
            }

            BoundingBoxXYZ bounds = placed.get_BoundingBox(sheet);
            return bounds == null ? null : SheetArea.From(bounds.Min, bounds.Max);
        }
    }
}
