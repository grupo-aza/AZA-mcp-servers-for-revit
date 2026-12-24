using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Files
{
    public sealed class ExportDwgRequest : ExportRequest
    {
        public List<long> ViewIds { get; set; }
        public string Setup { get; set; }
        public bool ViewsAsXrefs { get; set; }
    }

    public class ExportDwgCommand : ExportCommand<ExportDwgRequest>
    {
        public override string CommandName => "export_dwg";

        public ExportDwgCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override void Export(Document doc, ExportDwgRequest request, ExportFolder folder)
        {
            List<View> views = PrintableViews(doc, request.ViewIds);
            List<string> names = NamesFor(views);
            folder.CheckFree(names.Select(n => n + ".dwg"));
            DWGExportOptions options = Options(doc, request.Setup);
            options.MergedViews = !request.ViewsAsXrefs;

            for (int i = 0; i < views.Count; i++)
            {
                string part = Directory.CreateDirectory(Path.Combine(folder.Work, i.ToString())).FullName;
                if (!doc.Export(part, names[i], new List<ElementId> { views[i].Id }, options))
                {
                    throw new InvalidOperationException($"Revit couldn't export '{names[i]}' to DWG.");
                }

                Collect(part, folder.Work, names[i]);
            }
        }

        private static DWGExportOptions Options(Document doc, string setup)
        {
            if (string.IsNullOrWhiteSpace(setup))
            {
                return ExportDWGSettings.GetActivePredefinedSettings(doc)?.GetDWGExportOptions() ?? new DWGExportOptions();
            }

            IList<string> saved = BaseExportOptions.GetPredefinedSetupNames(doc);
            string name = saved.FirstOrDefault(s => string.Equals(s, setup.Trim(), StringComparison.CurrentCultureIgnoreCase))
                ?? throw new ArgumentException(
                    $"The project has no export setup '{setup}'. {(saved.Count > 0 ? "It has: " + string.Join("; ", saved) : "It has none saved")}.");
            return DWGExportOptions.GetPredefinedOptions(doc, name);
        }

        private static void Collect(string part, string work, string name)
        {
            // Plot settings from old AutoCAD versions, which Revit writes beside each drawing.
            List<string> files = Directory.GetFiles(part)
                .Where(f => !f.EndsWith(".pcp", StringComparison.OrdinalIgnoreCase))
                .ToList();
            int drawings = files.Count(IsDrawing);
            foreach (string file in files)
            {
                // Drawings with external references find them by name, so only a drawing on its own can be renamed.
                string target = IsDrawing(file) && drawings == 1 ? name + ".dwg" : Path.GetFileName(file);
                string destination = Path.Combine(work, target);
                if (File.Exists(destination))
                {
                    throw new InvalidOperationException($"Two exported views need a file named '{target}'. Export them separately, to different folders.");
                }

                File.Move(file, destination);
            }
        }

        private static bool IsDrawing(string file) => file.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase);
    }
}
