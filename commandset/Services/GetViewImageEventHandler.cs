using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Services
{
    /// <summary>Exports a view as a PNG, or a temporary 3D view cut around some elements.</summary>
    public class GetViewImageEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        /// <summary>AI clients reject images of around 5 MB once encoded as text.</summary>
        private const int MaxBytes = 3500000;

        private const double MarginFeet = 500 / 304.8;

        public long? ViewId { get; set; }

        public string ViewName { get; set; }

        public List<long> ElementIds { get; set; }

        public bool OnlyVisibleArea { get; set; }

        public int Pixels { get; set; }

        public object Result { get; private set; }

        public void Execute(UIApplication app)
        {
            Document doc = app.ActiveUIDocument.Document;
            if (ElementIds.Count > 0)
            {
                if (ViewId.HasValue || !string.IsNullOrWhiteSpace(ViewName) || OnlyVisibleArea)
                {
                    throw new ArgumentException("elementIds makes its own 3D view, so don't combine it with viewId, viewName or onlyVisibleArea.");
                }

                BoundingBoxXYZ box = BoxAround(doc);
                ModelSession.RunTemporarily(doc, "view image", () =>
                {
                    View3D view = CreateViewAround(doc, box);
                    Result = Export(doc, view, "Temporary 3D view cut around the requested elements; it isn't in the project.");
                });
                return;
            }

            View shown = app.ActiveUIDocument.ActiveGraphicalView;
            if (OnlyVisibleArea)
            {
                if (ViewId.HasValue || !string.IsNullOrWhiteSpace(ViewName))
                {
                    throw new ArgumentException("onlyVisibleArea shows the view the user has open, so don't combine it with viewId or viewName.");
                }

                Result = Export(doc, shown ?? throw NoOpenView(), "The area of the view the user sees right now.");
                return;
            }

            Result = Export(doc, FindView(doc) ?? shown ?? throw NoOpenView(), null);
        }

        private static InvalidOperationException NoOpenView() =>
            new InvalidOperationException("No drawing, 3D view or sheet is open. Give viewId or viewName.");

        private View FindView(Document doc)
        {
            if (ViewId.HasValue)
            {
                View view = doc.GetElement(ViewId.Value.ToRevitElementId()) as View;
                return view != null && !view.IsTemplate
                    ? view
                    : throw new ArgumentException($"{ViewId} is not a view in this model.");
            }

            if (string.IsNullOrWhiteSpace(ViewName))
            {
                return null;
            }

            string name = ViewName.Trim();
            List<View> views = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate && v.CanBePrinted)
                .ToList();
            List<View> matches = views
                .Where(v => Same(v.Name, name) || v is ViewSheet sheet && Same(sheet.SheetNumber, name))
                .ToList();
            if (matches.Count == 1)
            {
                return matches[0];
            }

            // Views of different types can share a name, such as a floor and a ceiling plan of one level.
            IEnumerable<View> options = matches.Count > 1
                ? matches
                : views.Where(v => v.Name.IndexOf(name, StringComparison.CurrentCultureIgnoreCase) >= 0).Take(20);
            string list = string.Join("; ", options.Select(v => $"{v.Id.GetValue()} = '{v.Name}' ({v.ViewType})"));
            throw new ArgumentException(
                (matches.Count > 1 ? $"More than one view is named '{ViewName}'. Give viewId: " : $"No view or sheet is named '{ViewName}'. ") +
                (list.Length > 0 ? list : "No similar names either."));
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);

        private BoundingBoxXYZ BoxAround(Document doc)
        {
            XYZ min = null;
            XYZ max = null;
            var missing = new List<long>();
            foreach (long id in ElementIds)
            {
                BoundingBoxXYZ box = doc.GetElement(id.ToRevitElementId())?.get_BoundingBox(null);
                if (box == null)
                {
                    missing.Add(id);
                    continue;
                }

                min = min == null ? box.Min : new XYZ(Math.Min(min.X, box.Min.X), Math.Min(min.Y, box.Min.Y), Math.Min(min.Z, box.Min.Z));
                max = max == null ? box.Max : new XYZ(Math.Max(max.X, box.Max.X), Math.Max(max.Y, box.Max.Y), Math.Max(max.Z, box.Max.Z));
            }

            if (missing.Count > 0)
            {
                throw new ArgumentException($"These ids don't exist or have no 3D geometry: {string.Join(", ", missing)}");
            }

            var margin = new XYZ(MarginFeet, MarginFeet, MarginFeet);
            return new BoundingBoxXYZ { Min = min - margin, Max = max + margin };
        }

        private static View3D CreateViewAround(Document doc, BoundingBoxXYZ box)
        {
            ViewFamilyType type = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(t => t.ViewFamily == ViewFamily.ThreeDimensional)
                ?? throw new InvalidOperationException("This model has no 3D view type.");

            var failures = new FailureCollector();
            using (Transaction transaction = failures.Start(doc, "AZAMCP: temporary view"))
            {
                View3D view = View3D.CreateIsometric(doc, type.Id);

                // A template from the view type could hide the elements or lock the settings below.
                view.ViewTemplateId = ElementId.InvalidElementId;
                view.SetSectionBox(box);
                view.DetailLevel = ViewDetailLevel.Fine;
                view.DisplayStyle = DisplayStyle.ShadingWithEdges;
                if (transaction.Commit() != TransactionStatus.Committed)
                {
                    throw new InvalidOperationException($"Revit couldn't create the temporary view: {string.Join(" ", failures.Errors)}");
                }

                return view;
            }
        }

        private object Export(Document doc, View view, string note)
        {
            if (!view.CanBePrinted)
            {
                throw new InvalidOperationException($"Revit can't export '{view.Name}' ({view.ViewType}) as an image. For schedules, use get_schedule_data.");
            }

            int pixels = Pixels;
            FitDirectionType direction = FitDirectionType.Horizontal;
            while (true)
            {
                byte[] image = ExportOnce(doc, view, pixels, direction);
                (int width, int height) = PngInfo.ReadSize(image);

                // Revit fits one direction only, so a tall view comes out much larger than asked.
                if (direction == FitDirectionType.Horizontal && height > width && height > pixels)
                {
                    direction = FitDirectionType.Vertical;
                    continue;
                }

                if (image.Length > MaxBytes && pixels > 512)
                {
                    pixels = pixels * 2 / 3;
                    continue;
                }

                return new
                {
                    view = new { id = ElementIds.Count > 0 ? (long?)null : view.Id.GetValue(), name = view.Name, type = view.ViewType.ToString() },
                    note,
                    width,
                    height,
                    image = Convert.ToBase64String(image)
                };
            }
        }

        private byte[] ExportOnce(Document doc, View view, int pixels, FitDirectionType direction)
        {
            // Revit adds the view's name to the file name it is given, so export alone into an empty folder.
            string folder = Path.Combine(Path.GetTempPath(), "AZAMCP-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var options = new ImageExportOptions
                {
                    FilePath = Path.Combine(folder, "view"),
                    ExportRange = OnlyVisibleArea ? ExportRange.VisibleRegionOfCurrentView : ExportRange.SetOfViews,
                    HLRandWFViewsFileType = ImageFileType.PNG,
                    ShadowViewsFileType = ImageFileType.PNG,
                    ImageResolution = ImageResolution.DPI_150,
                    ZoomType = ZoomFitType.FitToPage,
                    FitDirection = direction,
                    PixelSize = pixels
                };
                if (!OnlyVisibleArea)
                {
                    options.SetViewsAndSheets(new List<ElementId> { view.Id });
                }

                doc.ExportImage(options);
                string file = Directory.GetFiles(folder, "*.png", SearchOption.AllDirectories).FirstOrDefault()
                    ?? throw new InvalidOperationException($"Revit reported no error but exported no image of '{view.Name}'.");
                return File.ReadAllBytes(file);
            }
            finally
            {
                TryDelete(folder);
            }
        }

        private static void TryDelete(string folder)
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // An antivirus can hold the new file for a moment; Windows clears the temp folder later.
                System.Diagnostics.Trace.WriteLine($"AZAMCP left {folder} behind: {ex.Message}");
            }
        }

        public bool WaitForCompletion(int timeoutMilliseconds = 10000) => throw new NotSupportedException();

        public string GetName() => "AZAMCP: view image";
    }
}
