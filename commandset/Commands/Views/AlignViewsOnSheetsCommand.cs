using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    public sealed class AlignViewsOnSheetsRequest
    {
        public long ReferenceViewId { get; set; }
        public List<long> ViewIds { get; set; }

        /// <summary>"model" puts the same point of the building at the same place on each sheet; "center" uses the middle of the views.</summary>
        public string By { get; set; }
    }

    /// <summary>Moves views to where a reference view is on its own sheet.</summary>
    public class AlignViewsOnSheetsCommand : ModelCommand<AlignViewsOnSheetsRequest>
    {
        public override string CommandName => "align_views_on_sheets";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public AlignViewsOnSheetsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, AlignViewsOnSheetsRequest request)
        {
            CheckCount(request.ViewIds, "viewIds", 100);
            ILookup<ElementId, Viewport> ports = new FilteredElementCollector(doc)
                .OfClass(typeof(Viewport)).Cast<Viewport>()
                .Where(p => doc.GetElement(p.SheetId) is ViewSheet)
                .ToLookup(p => p.ViewId);
            Viewport reference = PortOf(doc, ports, request.ReferenceViewId);
            List<Viewport> others = request.ViewIds.Distinct()
                .Where(id => id != request.ReferenceViewId)
                .Select(id => PortOf(doc, ports, id))
                .ToList();
            List<XYZ> shifts = null;
            Change(doc, "Align views on sheets", () => shifts = ForEach(others, "View", port =>
            {
                XYZ shift = request.By == "center" ? reference.GetBoxCenter() - port.GetBoxCenter() : Shift(doc, reference, port);
                shift = new XYZ(shift.X, shift.Y, 0);
                port.SetBoxCenter(port.GetBoxCenter() + shift);
                return shift;
            }));

            return new
            {
                success = true,
                views = others.Select((port, i) =>
                {
                    var sheet = (ViewSheet)doc.GetElement(port.SheetId);
                    Outline box = port.GetBoxOutline();
                    SheetArea paper = SheetArea.Of(sheet);
                    SheetArea area = SheetArea.From(box.MinimumPoint, box.MaximumPoint);
                    PointMm moved = PointMm.From(shifts[i]);
                    return new
                    {
                        viewId = port.ViewId.GetValue(),
                        name = doc.GetElement(port.ViewId).Name,
                        sheet = sheet.SheetNumber,
                        moved = new { x = moved.X, y = moved.Y },
                        fitsOnSheet = paper?.Contains(area)
                    };
                })
            };
        }

        private static Viewport PortOf(Document doc, ILookup<ElementId, Viewport> ports, long viewId)
        {
            var view = ModelLookup.Get<View>(doc, viewId, "a view");
            return ports[view.Id].FirstOrDefault()
                   ?? throw new ArgumentException($"'{view.Name}' is not on a sheet. Put it on one with place_views_on_sheet.");
        }

        private static XYZ Shift(Document doc, Viewport reference, Viewport port)
        {
            View wanted = ViewOf(doc, reference), view = ViewOf(doc, port);

            // Only the place on the sheet can change, so the views must already have the same scale and turn.
            if (wanted.Scale != view.Scale || reference.Rotation != port.Rotation
                || !wanted.RightDirection.IsAlmostEqualTo(view.RightDirection) || !wanted.UpDirection.IsAlmostEqualTo(view.UpDirection))
            {
                throw new ArgumentException(
                    $"'{view.Name}' has another scale or looks in another direction than the reference, so no single position aligns the building. Use by 'center'.");
            }

            return OriginOnSheet(wanted, reference) - OriginOnSheet(view, port);
        }

        private static View ViewOf(Document doc, Viewport port)
        {
            var view = (View)doc.GetElement(port.ViewId);
            if (view.ViewType == ViewType.DraftingView || view.ViewType == ViewType.Legend || (view as View3D)?.IsPerspective == true)
            {
                throw new ArgumentException($"'{view.Name}' ({view.ViewType}) has no position in the building. Use by 'center'.");
            }

            int parts = view.CropBoxActive ? view.GetCropRegionShapeManager().NumberOfSplitRegions : 1;
            return parts <= 1
                ? view
                : throw new ArgumentException($"'{view.Name}' is split in {parts} parts, so it can't be aligned by the building. Use by 'center'.");
        }

        /// <summary>Where the project's origin falls on the sheet. Revit's own transforms for this only exist since 2023.</summary>
        private static XYZ OriginOnSheet(View view, Viewport port)
        {
            // The viewport's center is the center of the view's outline, which is measured on paper from the view's origin.
            BoundingBoxUV outline = view.Outline;
            double x = -view.Origin.DotProduct(view.RightDirection) / view.Scale - (outline.Min.U + outline.Max.U) / 2;
            double y = -view.Origin.DotProduct(view.UpDirection) / view.Scale - (outline.Min.V + outline.Max.V) / 2;
            XYZ fromCenter = port.Rotation == ViewportRotation.Clockwise ? new XYZ(y, -x, 0)
                : port.Rotation == ViewportRotation.Counterclockwise ? new XYZ(-y, x, 0)
                : new XYZ(x, y, 0);
            return port.GetBoxCenter() + fromCenter;
        }
    }
}
