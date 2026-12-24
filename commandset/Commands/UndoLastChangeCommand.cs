using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Services;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands
{
    public class UndoLastChangeCommand : RevitCommandBase
    {
        private const int UndoTimeoutMilliseconds = 20000;

        private readonly object _executionLock = new object();

        private UndoLastChangeEventHandler _handler => (UndoLastChangeEventHandler)Handler;

        public override string CommandName => "undo_last_change";

        public UndoLastChangeCommand(UIApplication uiApp)
            : base(new UndoLastChangeEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            lock (_executionLock)
            {
                // Revit carries out a posted command only after the handler returns, so this takes two visits.
                UndoLastChangeEventHandler handler = _handler;
                handler.Pending = null;
                RaiseAndWaitForCompletion(15000);
                handler.Pending.Happened.Wait(UndoTimeoutMilliseconds);
                RaiseAndWaitForCompletion(15000);

                ChangeJournal.Entry undone = handler.Undone;
                ChangeJournal.Entry next = handler.Next;
                return new
                {
                    success = true,
                    undone = Describe(undone),
                    addedElementsRemoved = undone.Changes.Added.Count,
                    deletedElementsRestored = undone.Changes.Deleted.Count,
                    modifiedElementsReverted = undone.Changes.Modified.Count,
                    nextUndo = next == null ? null : Describe(next)
                };
            }
        }

        private static object Describe(ChangeJournal.Entry entry) =>
            new { command = entry.Command, madeAt = entry.MadeAt.ToString("HH:mm:ss") };
    }
}
