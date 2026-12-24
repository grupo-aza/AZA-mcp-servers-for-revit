using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Files
{
    public sealed class SaveModelRequest
    {
    }

    public class SaveModelCommand : ModelCommand<SaveModelRequest>
    {
        public override string CommandName => "save_model";

        public SaveModelCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, SaveModelRequest request)
        {
            bool hadChanges = doc.IsModified;
            Save(doc);
            return new
            {
                success = true,
                path = doc.PathName,
                hadChanges,
                note = doc.IsWorkshared ? "This saved the user's local file only. It didn't synchronize with the central model." : null
            };
        }

        internal static void Save(Document doc)
        {
            if (string.IsNullOrEmpty(doc.PathName))
            {
                throw new InvalidOperationException("This model was never saved. Ask the user to save it once in Revit and choose where.");
            }

            if (doc.IsReadOnly)
            {
                throw new InvalidOperationException("Revit opened this model as read-only, so it can't be saved.");
            }

            doc.Save();
        }
    }
}
