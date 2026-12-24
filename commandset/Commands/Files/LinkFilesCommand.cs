using System.IO;
using System.Reflection;
using Autodesk.Revit.DB;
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

            // OpenIFCDocument would be simpler, but it fails when Revit has no template set for IFC files, which is usual.
            Document host = app.Application.NewProjectDocument(UnitSystem.Metric);
            try
            {
                RunIfcImporter(host, ifc);
            }
            finally
            {
                host.Close(false);
            }

            return File.Exists(model)
                ? model
                : throw new InvalidOperationException($"Revit couldn't convert '{ifc}'. The log beside it may say why.");
        }

        /// <summary>
        /// Links the IFC to a throwaway model with Revit's own importer, which writes the converted model beside the IFC.
        /// The importer isn't part of the API, hence the reflection.
        /// </summary>
        private static void RunIfcImporter(Document host, string ifc)
        {
            var options = new Dictionary<string, string> { ["Action"] = "Link", ["Intent"] = "Reference" };
            Assembly assembly = IfcImporterAssembly();
            Type type = assembly.GetType("Revit.IFC.Import.Importer", true);
            try
            {
                object importer = type.GetMethod("CreateImporter").Invoke(null, new object[] { host, ifc, options });
                MethodInfo link = type.GetMethod("ReferenceIFC");
                link.Invoke(importer, link.GetParameters().Length == 2 ? new object[] { host, ifc } : new object[] { host, ifc, options });
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                throw new InvalidOperationException($"Revit couldn't convert '{ifc}': {ex.InnerException.Message}", ex.InnerException);
            }
            finally
            {
                CloseIfcFile(assembly, type);
            }
        }

        /// <summary>
        /// ReferenceIFC leaves this to its caller. With the file still open, Revit stops with a fatal error when the user
        /// closes it, even hours later.
        /// </summary>
        private static void CloseIfcFile(Assembly assembly, Type importer)
        {
            PropertyInfo log = StaticProperty(importer, "TheLog");
            PropertyInfo file = StaticProperty(assembly.GetType("Revit.IFC.Import.Data.IFCImportFile", true), "TheFile");
            foreach (PropertyInfo property in new[] { log, file })
            {
                object open = property.GetValue(null);
                open?.GetType().GetMethod("Close", Type.EmptyTypes).Invoke(open, null);
            }

            // Older versions have no hybrid import.
            StaticProperty(importer, "TheHybridInfo")?.SetValue(null, null);
            log.SetValue(null, null);
        }

        private static PropertyInfo StaticProperty(Type type, string name) =>
            type.GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        private static Assembly IfcImporterAssembly()
        {
            const string Name = "Revit.IFC.Import";
            Assembly loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == Name);
            if (loaded != null)
            {
                return loaded;
            }

            string file = Path.Combine(Path.GetDirectoryName(typeof(Document).Assembly.Location), Name + ".dll");
            return File.Exists(file)
                ? Assembly.LoadFrom(file)
                : throw new InvalidOperationException(
                    "This Revit has no IFC importer where AZAMCP looks for it. Ask the user to link the IFC once in Revit (Insert > Link IFC).");
        }

        private static ElementId Link(UIApplication app, Document doc, FileLink file, string model)
        {
            ImportPlacement placement = file.SharedCoordinates ? ImportPlacement.Shared : ImportPlacement.Origin;
            if (model == null)
            {
                var options = new DWGImportOptions { Placement = placement, ThisViewOnly = file.OnlyInView };
                return doc.Link(file.Path, options, ModelLookup.ViewOrOpen(app, doc, file.ViewId), out ElementId drawing)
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
