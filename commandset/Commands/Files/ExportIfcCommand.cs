using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Files
{
    public sealed class ExportIfcRequest : ExportRequest
    {
        public string FileName { get; set; }
        public string Version { get; set; }
        public long? ViewId { get; set; }
        public bool BaseQuantities { get; set; }
    }

    public class ExportIfcCommand : ExportCommand<ExportIfcRequest>
    {
        public override string CommandName => "export_ifc";

        public ExportIfcCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override void Export(Document doc, ExportIfcRequest request, ExportFolder folder)
        {
            string name = ExportFolder.SafeName(request.FileName ?? ModelFiles.Name(doc));
            folder.CheckFree(new[] { name + ".ifc" });
            var options = new IFCExportOptions
            {
                FileVersion =
                    request.Version == "IFC4 Reference View" ? IFCVersion.IFC4RV
                    : request.Version == "IFC4 Design Transfer View" ? IFCVersion.IFC4DTV
                    : IFCVersion.IFC2x3CV2,
                ExportBaseQuantities = request.BaseQuantities
            };
            if (request.ViewId.HasValue)
            {
                options.FilterViewId = ModelLookup.Get<View>(doc, request.ViewId.Value, "a view").Id;
            }

            // Revit demands a transaction, but exporting shouldn't change the model, so it's rolled back.
            using (var transaction = new Transaction(doc, "Export IFC"))
            {
                transaction.Start();
                bool exported = doc.Export(folder.Work, name, options);
                transaction.RollBack();
                if (!exported)
                {
                    throw new InvalidOperationException("Revit couldn't export the model to IFC.");
                }
            }
        }
    }
}
