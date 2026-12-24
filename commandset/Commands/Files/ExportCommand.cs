using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Files
{
    public class ExportRequest
    {
        public string Folder { get; set; }
        public bool Overwrite { get; set; }
    }

    /// <summary>What the export commands share: where files go and how views become file names.</summary>
    public abstract class ExportCommand<TRequest> : ModelCommand<TRequest> where TRequest : ExportRequest, new()
    {
        protected ExportCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected abstract void Export(Document doc, TRequest request, ExportFolder folder);

        protected override object Run(UIApplication app, Document doc, TRequest request)
        {
            using (var folder = new ExportFolder(request.Folder ?? ModelFiles.DefaultFolder(doc), request.Overwrite))
            {
                Export(doc, request, folder);
                List<string> files = folder.Publish();
                return new
                {
                    success = true,
                    folder = folder.Target,
                    files = files.Select(f => new { name = Path.GetFileName(f), sizeKB = (new FileInfo(f).Length + 1023) / 1024 })
                };
            }
        }

        protected static List<View> PrintableViews(Document doc, List<long> ids)
        {
            CheckCount(ids, "viewIds", 300);
            List<View> views = ids.Distinct().Select(id => ModelLookup.Get<View>(doc, id, "a view or sheet")).ToList();
            List<string> refused = views.Where(v => v.IsTemplate || !v.CanBePrinted).Select(v => $"{v.Id.GetValue()} = '{v.Name}' ({v.ViewType})").ToList();
            return refused.Count == 0
                ? views
                : throw new ArgumentException($"Revit can't export these as drawings: {string.Join("; ", refused.Take(20))}.");
        }

        protected static List<string> NamesFor(IEnumerable<View> views) =>
            ExportFolder.UniqueNames(views.Select(v => v is ViewSheet sheet ? $"{sheet.SheetNumber} - {sheet.Name}" : v.Name));
    }

    internal static class ModelFiles
    {
        private const string FolderName = "Exportados";

        public static string DefaultFolder(Document doc, string name = FolderName) =>
            Path.Combine(Path.GetDirectoryName(PathOnDisk(doc, "Give the folder to save to.")), name);

        /// <param name="otherwise">What the AI can do when the model has no file on this computer.</param>
        public static string PathOnDisk(Document doc, string otherwise)
        {
            string path = doc.PathName;
            if (string.IsNullOrEmpty(path))
            {
                throw new InvalidOperationException($"This model was never saved, so it has no folder. {otherwise}");
            }

            return !doc.IsModelInCloud && File.Exists(path)
                ? path
                : throw new InvalidOperationException($"This model isn't a file on this computer or network ({path}). {otherwise}");
        }

        public static string Name(Document doc) => Path.GetFileNameWithoutExtension(
            string.IsNullOrEmpty(doc.PathName) ? doc.Title + ".rvt" : doc.PathName);
    }
}
