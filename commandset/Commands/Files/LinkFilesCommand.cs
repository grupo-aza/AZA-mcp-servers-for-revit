using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.IFC;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Files
{
    public sealed class LinkFilesRequest
    {
        public List<FileLink> Files { get; set; }
    }

    public sealed class FileLink
    {
        public string Path { get; set; }
        public bool SharedCoordinates { get; set; }

        /// <summary>DWG only: the view whose level it's placed on.</summary>
        public long? ViewId { get; set; }

        /// <summary>DWG only.</summary>
        public bool OnlyInView { get; set; }
    }

    /// <summary>Links Revit models, IFC and DWG files to the open model.</summary>
    public class LinkFilesCommand : ModelCommand<LinkFilesRequest>
    {
        public override string CommandName => "link_files";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public LinkFilesCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, LinkFilesRequest request)
        {
            CheckCount(request.Files, "files", 20);

            // Before the transaction, because converting an IFC opens and saves another model.
            List<string> models = ForEach(request.Files, "File", file => Prepare(app, file));
            List<ElementId> links = null;
            Change(doc, "Link files", () => links = ForEach(
                request.Files.Zip(models, (file, model) => new { file, model }).ToList(), "File", f => Link(app, doc, f.file, f.model)));
            return new
            {
                success = true,
                links = links.Select((id, i) => new { path = request.Files[i].Path, elementId = id.GetValue(), name = doc.GetElement(id)?.Name })
            };
        }

        private static string Extension(FileLink file) => Path.GetExtension(file.Path).ToLowerInvariant();

        /// <returns>The Revit model to link, or null for a DWG.</returns>
        private static string Prepare(UIApplication app, FileLink file)
        {
            if (string.IsNullOrWhiteSpace(file.Path) || !Path.IsPathRooted(file.Path) || !File.Exists(file.Path))
            {
                throw new ArgumentException($"'{file.Path}' is not the full path of a file that exists.");
            }

            switch (Extension(file))
            {
                case ".rvt": return file.Path;
                case ".dwg":
                case ".dxf": return null;
                case ".ifc": return ConvertIfc(app, file.Path);
                default: throw new ArgumentException($"'{file.Path}' can't be linked. Use a .rvt, .ifc, .dwg or .dxf file.");
            }
        }

        /// <summary>Revit links an IFC through a model it keeps beside it, with the same name plus ".RVT".</summary>
        private static string ConvertIfc(UIApplication app, string ifc)
        {
            string model = ifc + ".RVT";
            if (File.Exists(model) && File.GetLastWriteTimeUtc(model) > File.GetLastWriteTimeUtc(ifc))
            {
                return model;
            }

            Document converted = app.Application.OpenIFCDocument(
                ifc, new IFCImportOptions { Action = IFCImportAction.Link, Intent = IFCImportIntent.Reference });
            try
            {
                converted.SaveAs(model, new SaveAsOptions { OverwriteExistingFile = true });
            }
            finally
            {
                converted.Close(false);
            }

            return model;
        }

        private static ElementId Link(UIApplication app, Document doc, FileLink file, string model)
        {
            ImportPlacement placement = file.SharedCoordinates ? ImportPlacement.Shared : ImportPlacement.Origin;
            if (model == null)
            {
                var options = new DWGImportOptions { Placement = placement, ThisViewOnly = file.OnlyInView };
                return doc.Link(file.Path, options, ModelLookup.ViewOrOpen(app, file.ViewId), out ElementId drawing)
                    ? drawing
                    : throw new InvalidOperationException($"Revit couldn't link '{file.Path}'.");
            }

            var linkOptions = new RevitLinkOptions(false);
            LinkLoadResult result = Extension(file) == ".ifc"
                ? RevitLinkType.CreateFromIFC(doc, file.Path, model, false, linkOptions)
                : RevitLinkType.Create(doc, ModelPathUtils.ConvertUserVisiblePathToModelPath(model), linkOptions);
            return result.LoadResult == LinkLoadResultType.LinkLoaded
                ? RevitLinkInstance.Create(doc, result.ElementId, placement).Id
                : throw new InvalidOperationException($"Revit couldn't load '{file.Path}' as a link ({result.LoadResult}).");
        }
    }
}
