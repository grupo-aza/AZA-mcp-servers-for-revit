using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Files
{
    public sealed class SaveModelCopyRequest
    {
        public string Path { get; set; }
        public bool SaveFirst { get; set; }
    }

    /// <summary>
    /// Copies the model's file. Revit's own "save as" would leave the user working in the copy without noticing.
    /// </summary>
    public class SaveModelCopyCommand : ModelCommand<SaveModelCopyRequest>
    {
        public override string CommandName => "save_model_copy";

        public SaveModelCopyCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, SaveModelCopyRequest request)
        {
            string source = ModelFiles.PathOnDisk(doc, "Ask the user to save it to a file first.");
            string target = request.Path ?? Path.Combine(
                ModelFiles.DefaultFolder(doc),
                $"{Path.GetFileNameWithoutExtension(source)} - cópia {DateTime.Now:yyyy-MM-dd HHmm}{Path.GetExtension(source)}");
            if (!Path.IsPathRooted(target) || !string.Equals(Path.GetExtension(target), Path.GetExtension(source), StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"path must be a full path that ends in {Path.GetExtension(source)}.");
            }

            if (File.Exists(target))
            {
                throw new InvalidOperationException($"{target} already exists, so nothing was copied. Choose another name.");
            }

            if (doc.IsModified)
            {
                if (!request.SaveFirst)
                {
                    throw new InvalidOperationException(
                        "The open model has changes that aren't saved, and the copy would miss them. If the user agrees to save the open model too, use saveFirst.");
                }

                SaveModelCommand.Save(doc);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target));
            Copy(source, target);
            return new
            {
                success = true,
                path = target,
                sizeMB = Math.Round(new FileInfo(target).Length / 1048576.0, 1),
                note = doc.IsWorkshared
                    ? "This model is workshared, and so is the copy. To use it on its own, open it with 'Detach from Central'."
                    : null
            };
        }

        private static void Copy(string source, string target)
        {
            // Revit keeps the file open, so allow for that.
            using (var from = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var to = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
            {
                from.CopyTo(to);
            }
        }
    }
}
