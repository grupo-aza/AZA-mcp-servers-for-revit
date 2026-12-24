using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.DB;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>Exports a view as a PNG that an AI client accepts.</summary>
    public sealed class ViewImage
    {
        /// <summary>AI clients reject images of around 5 MB once encoded as text.</summary>
        private const int MaxBytes = 3500000;

        public int Width { get; private set; }

        public int Height { get; private set; }

        public string Base64 { get; private set; }

        /// <param name="pixels">Length of the longer side.</param>
        /// <param name="onlyVisibleArea">The part of the open view on the user's screen, whatever the view given.</param>
        public static ViewImage Export(Document doc, View view, int pixels, bool onlyVisibleArea = false)
        {
            FitDirectionType direction = FitDirectionType.Horizontal;
            while (true)
            {
                byte[] image = ExportOnce(doc, view, pixels, direction, onlyVisibleArea);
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

                return new ViewImage { Width = width, Height = height, Base64 = Convert.ToBase64String(image) };
            }
        }

        /// <summary>
        /// For small drawings in a view that Revit exports with a lot of empty paper around, which it does for the views of
        /// 2D families because of their reference planes.
        /// </summary>
        public static ViewImage ExportTrimmed(Document doc, View view, int pixels)
        {
            Int32Rect? content = Content(Read(ExportOnce(doc, view, pixels, FitDirectionType.Horizontal, false)), out double part);
            if (content == null)
            {
                return Export(doc, view, pixels);
            }

            // Once more, large enough for the drawing alone to fill the size asked for.
            int whole = (int)Math.Min(pixels / Math.Max(part, 0.01), 8000);
            BitmapSource page = Read(ExportOnce(doc, view, whole, FitDirectionType.Horizontal, false));
            var trimmed = new CroppedBitmap(page, Content(page, out _) ?? new Int32Rect(0, 0, page.PixelWidth, page.PixelHeight));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(trimmed));
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                return new ViewImage { Width = trimmed.PixelWidth, Height = trimmed.PixelHeight, Base64 = Convert.ToBase64String(stream.ToArray()) };
            }
        }

        private static BitmapSource Read(byte[] png)
        {
            using (var stream = new MemoryStream(png))
            {
                BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                return new FormatConvertedBitmap(frame, PixelFormats.Gray8, null, 0);
            }
        }

        /// <summary>The part of the page that isn't white, with a small margin. Null when all of it is.</summary>
        /// <param name="part">How much of the page's longer side it takes, from 0 to 1.</param>
        private static Int32Rect? Content(BitmapSource page, out double part)
        {
            int width = page.PixelWidth, height = page.PixelHeight;
            var pixels = new byte[width * height];
            page.CopyPixels(pixels, width, 0);
            int left = width, top = height, right = -1, bottom = -1;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i] < 250)
                {
                    left = Math.Min(left, i % width);
                    right = Math.Max(right, i % width);
                    top = Math.Min(top, i / width);
                    bottom = i / width;
                }
            }

            part = 1;
            if (right < 0)
            {
                return null;
            }

            int margin = Math.Max(width, height) / 100 + 2;
            left = Math.Max(left - margin, 0);
            top = Math.Max(top - margin, 0);
            right = Math.Min(right + margin, width - 1);
            bottom = Math.Min(bottom + margin, height - 1);
            part = Math.Max(right - left + 1, bottom - top + 1) / (double)Math.Max(width, height);
            return new Int32Rect(left, top, right - left + 1, bottom - top + 1);
        }

        private static byte[] ExportOnce(Document doc, View view, int pixels, FitDirectionType direction, bool onlyVisibleArea)
        {
            // Revit adds the view's name to the file name it is given, so export alone into an empty folder.
            string folder = Path.Combine(Path.GetTempPath(), "AZAMCP-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var options = new ImageExportOptions
                {
                    FilePath = Path.Combine(folder, "view"),
                    ExportRange = onlyVisibleArea ? ExportRange.VisibleRegionOfCurrentView : ExportRange.SetOfViews,
                    HLRandWFViewsFileType = ImageFileType.PNG,
                    ShadowViewsFileType = ImageFileType.PNG,
                    ImageResolution = ImageResolution.DPI_150,
                    ZoomType = ZoomFitType.FitToPage,
                    FitDirection = direction,
                    PixelSize = pixels
                };
                if (!onlyVisibleArea)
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
    }
}
