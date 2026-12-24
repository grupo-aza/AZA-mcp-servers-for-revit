using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Files
{
    public sealed class ExportPdfRequest : ExportRequest
    {
        public List<long> ViewIds { get; set; }
        public bool Combine { get; set; }
        public string FileName { get; set; }
        public string Color { get; set; }
    }

    public class ExportPdfCommand : ExportCommand<ExportPdfRequest>
    {
        public override string CommandName => "export_pdf";

        public ExportPdfCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override void Export(Document doc, ExportPdfRequest request, ExportFolder folder)
        {
#if REVIT2022_OR_GREATER
            List<View> views = PrintableViews(doc, request.ViewIds);
            if (request.Combine)
            {
                string name = ExportFolder.SafeName(request.FileName ?? ModelFiles.Name(doc));
                folder.CheckFree(new[] { name + ".pdf" });
                Write(doc, folder.Work, name, views, request.Color);
                return;
            }

            List<string> names = NamesFor(views);
            folder.CheckFree(names.Select(n => n + ".pdf"));

            // One export for each, because Revit names the files by its own rules when it splits them itself.
            for (int i = 0; i < views.Count; i++)
            {
                Write(doc, folder.Work, names[i], new List<View> { views[i] }, request.Color);
            }
#else
            throw new NotSupportedException("Revit only lets add-ins export PDF from version 2022 on. Ask the user to print to PDF.");
#endif
        }

#if REVIT2022_OR_GREATER
        private static void Write(Document doc, string folder, string name, List<View> views, string color)
        {
            var options = new PDFExportOptions
            {
                // Without it FileName is ignored, even for a single view.
                Combine = true,
                FileName = name,
                PaperFormat = ExportPaperFormat.Default,
                ZoomType = ZoomType.Zoom,
                ZoomPercentage = 100,
                ColorDepth =
                    color == "grayscale" ? ColorDepthType.GrayScale
                    : color == "blackAndWhite" ? ColorDepthType.BlackLine
                    : ColorDepthType.Color,
                HideCropBoundaries = true,
                HideReferencePlane = true,
                HideScopeBoxes = true,
                HideUnreferencedViewTags = true,
                StopOnError = true
            };
            if (!doc.Export(folder, views.Select(v => v.Id).ToList(), options))
            {
                throw new InvalidOperationException($"Revit couldn't export '{name}' to PDF.");
            }
        }
#endif
    }
}
