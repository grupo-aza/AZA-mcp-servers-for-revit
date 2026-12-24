using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Services
{
    /// <summary>The first run asks Revit to undo; the second, once it did, checks the result.</summary>
    public class UndoLastChangeEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        public ModelSession.PendingUndo Pending { get; set; }

        public ChangeJournal.Entry Undone { get; private set; }

        public ChangeJournal.Entry Next { get; private set; }

        public void Execute(UIApplication app)
        {
            if (Pending == null)
            {
                Pending = ModelSession.PostUndo(app);
                return;
            }

            Undone = ModelSession.FinishUndo(app, Pending);
            Next = ModelSession.NextUndo(app);
        }

        public bool WaitForCompletion(int timeoutMilliseconds = 10000) => throw new NotSupportedException();

        public string GetName() => "AZAMCP: undo last change";
    }
}
