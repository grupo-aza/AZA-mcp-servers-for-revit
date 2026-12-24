using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>What a command does to the model, which decides how it can be rehearsed and undone.</summary>
    public enum ModelAccess
    {
        /// <summary>Only reads, or changes nothing Revit can undo, such as the selection.</summary>
        ReadOnly,

        /// <summary>Changes the model. Runs in a transaction group, so it is one step in Revit's undo list.</summary>
        Changes,

        /// <summary>
        /// Changes the model and may do things Revit forbids inside a transaction group, such as saving.
        /// Only a rehearsal puts it in one.
        /// </summary>
        ChangesOnItsOwn,

        /// <summary>Changes the model and the open view, so it can't be rehearsed.</summary>
        ChangesOpenView
    }

    /// <summary>One request's settings, and what it did to the model.</summary>
    public sealed class ModelRequest
    {
        public ModelAccess Access { get; set; }
        public bool DryRun { get; set; }

        /// <summary>Null when the command didn't change the model.</summary>
        public ModelChangeReport Report { get; set; }

        /// <summary>The failures and dialogs Revit raised while the command ran. Null until it runs.</summary>
        public CommandGuard Guard { get; set; }
    }

    public sealed class ModelChangeReport
    {
        public bool DryRun { get; set; }
        public string Note { get; set; }
        public bool CanUndo { get; set; }
        public ChangeSummary Added { get; set; }
        public ChangeSummary Modified { get; set; }
        public ChangeSummary Deleted { get; set; }
    }

    public sealed class ChangeSummary
    {
        public int Count { get; set; }

        /// <summary>Null when it can't be known: elements that are gone have no category to read.</summary>
        public Dictionary<string, int> ByCategory { get; set; }

        /// <summary>At most the first 100.</summary>
        public List<long> Ids { get; set; }
    }

    /// <summary>
    /// Runs commands so that their effect on the model can be reported, rehearsed and undone.
    /// Everything here runs on Revit's thread.
    /// </summary>
    public static class ModelSession
    {
        private const int MaxIds = 100;

        private static readonly ChangeJournal Journal = new ChangeJournal();
        private static bool _subscribed;
        private static ModelChanges _recording;
        private static int _recordingDocument;
        private static PendingUndo _pendingUndo;

        /// <summary>An undo that was handed to Revit and hasn't been confirmed yet.</summary>
        public sealed class PendingUndo
        {
            internal int Document { get; set; }
            internal ChangeJournal.Entry Entry { get; set; }

            /// <summary>Set once Revit reports that it undid something in the document.</summary>
            public ManualResetEventSlim Happened { get; } = new ManualResetEventSlim(false);
        }

        /// <summary>Runs a command's work and fills in the request's report.</summary>
        public static void Run(UIApplication app, string command, ModelRequest request, Action work)
        {
            Subscribe(app);

            Document doc = app.ActiveUIDocument?.Document;
            if (request.DryRun)
            {
                Rehearse(doc ?? throw new InvalidOperationException("No model is open in Revit."), command, request, work);
                return;
            }

            if (request.Access == ModelAccess.ReadOnly || doc == null)
            {
                work();
                return;
            }

            bool oneUndoStep = request.Access == ModelAccess.Changes;
            ModelChanges changes = Record(doc, () =>
            {
                if (!oneUndoStep)
                {
                    try
                    {
                        work();
                    }
                    catch
                    {
                        // It may have failed after committing some of its transactions.
                        Journal.ChangedOutside(_recordingDocument);
                        throw;
                    }

                    return;
                }

                using (var group = new TransactionGroup(doc, UndoName(command)))
                {
                    group.Start();
                    try
                    {
                        work();
                    }
                    catch
                    {
                        // The caller is told the command failed, so don't leave half of it in the model.
                        group.RollBack();
                        throw;
                    }

                    TransactionStatus status = group.Assimilate();
                    if (status != TransactionStatus.Committed)
                    {
                        throw new InvalidOperationException($"Revit didn't keep the changes (status {status}), so nothing was changed.");
                    }
                }
            });

            if (!changes.Any || !doc.IsValidObject)
            {
                return;
            }

            // Several separate undo steps can't be taken back as one, so don't offer it.
            bool canUndo = oneUndoStep || changes.Transactions == 1;
            int key = doc.GetHashCode();
            if (canUndo)
            {
                Journal.Add(key, new ChangeJournal.Entry { Command = command, MadeAt = DateTime.Now, Changes = changes });
            }
            else
            {
                Journal.ChangedOutside(key);
            }

            request.Report = new ModelChangeReport
            {
                CanUndo = canUndo,
                Added = Summarize(doc, changes.Added),
                Modified = Summarize(doc, changes.Modified),
                Deleted = Summarize(null, changes.Deleted)
            };
        }

        /// <summary>
        /// Does the work for real, measures the difference and rolls everything back. Added and deleted elements
        /// come from comparing the whole model before and after, not from what the command says it did.
        /// </summary>
        private static void Rehearse(Document doc, string command, ModelRequest request, Action work)
        {
            HashSet<long> before = AllIds(doc);
            var report = new ModelChangeReport { DryRun = true };
            var deleted = new HashSet<long>();

            Record(doc, () =>
            {
                using (var group = new TransactionGroup(doc, UndoName(command)))
                {
                    group.Start();
                    try
                    {
                        work();

                        HashSet<long> after = AllIds(doc);
                        deleted.UnionWith(before);
                        deleted.ExceptWith(after);
                        after.ExceptWith(before);
                        report.Added = Summarize(doc, after);

                        // Exclude what the comparison already counts.
                        report.Modified = Summarize(doc, _recording.Modified.Where(id => before.Contains(id) && !deleted.Contains(id)).ToList());
                    }
                    finally
                    {
                        TransactionStatus status = group.RollBack();
                        if (status != TransactionStatus.RolledBack)
                        {
                            throw new InvalidOperationException(
                                $"Revit didn't confirm that the rehearsal was rolled back (status {status}). Ask the user to check the model and press Ctrl+Z if anything changed.");
                        }
                    }
                }
            });

            if (!AllIds(doc).SetEquals(before))
            {
                throw new InvalidOperationException(
                    "The model doesn't have the same elements as before the rehearsal. Ask the user to check it and press Ctrl+Z if anything changed.");
            }

            // The deleted elements are back, so their categories can be read now.
            report.Deleted = Summarize(doc, deleted);
            report.Note = "Rehearsal only: everything was rolled back and the model is unchanged. Ids of added elements no longer exist.";
            request.Report = report;
        }

        /// <summary>
        /// For commands that only read but need something in the model for a moment, such as a view to export.
        /// Rolls it back and keeps it out of the change history.
        /// </summary>
        public static void RunTemporarily(Document doc, string name, Action work)
        {
            Record(doc, () =>
            {
                using (var group = new TransactionGroup(doc, UndoName(name)))
                {
                    group.Start();
                    try
                    {
                        work();
                    }
                    finally
                    {
                        TransactionStatus status = group.RollBack();
                        if (status != TransactionStatus.RolledBack)
                        {
                            throw new InvalidOperationException(
                                $"Revit didn't confirm that the temporary change was rolled back (status {status}). Ask the user to press Ctrl+Z if the model changed.");
                        }
                    }
                }
            });
        }

        /// <summary>Hands Revit its own Undo command. Throws when the last action in the model isn't ours.</summary>
        public static PendingUndo PostUndo(UIApplication app)
        {
            Subscribe(app);
            Document doc = app.ActiveUIDocument?.Document ?? throw new InvalidOperationException("No model is open in Revit.");
            int key = doc.GetHashCode();
            ChangeJournal.Entry entry = Journal.Last(key);
            if (entry == null)
            {
                throw new InvalidOperationException(Journal.WasOvertaken(key)
                    ? "The model was changed or synchronized after AZAMCP's last change, so undoing now would take away that later work. The user can still use Revit's own undo list."
                    : "AZAMCP has no change to undo in this model since it was opened or connected.");
            }

            RevitCommandId undo = RevitCommandId.LookupPostableCommandId(PostableCommand.Undo);
            if (undo == null || !app.CanPostCommand(undo))
            {
                throw new InvalidOperationException("Revit doesn't allow undoing right now. Ask the user to finish the current command or edit mode, then try again.");
            }

            var pending = new PendingUndo { Document = key, Entry = entry };
            _pendingUndo = pending;
            try
            {
                app.PostCommand(undo);
            }
            catch
            {
                _pendingUndo = null;
                throw;
            }

            return pending;
        }

        /// <summary>
        /// Checks in the model itself that the undo took back the recorded change. Always ends the pending undo, so
        /// one that Revit carries out later counts as somebody else's.
        /// </summary>
        public static ChangeJournal.Entry FinishUndo(UIApplication app, PendingUndo pending)
        {
            _pendingUndo = null;
            if (!pending.Happened.IsSet)
            {
                throw new InvalidOperationException(
                    "Revit didn't undo the change in time. Check the model before trying again: it may still do it once the user finishes what they are doing.");
            }

            Document doc = app.ActiveUIDocument?.Document;
            if (doc == null || doc.GetHashCode() != pending.Document)
            {
                Journal.ChangedOutside(pending.Document);
                throw new InvalidOperationException("Revit undid the change, but the user switched to another model, so the result couldn't be checked.");
            }

            ModelChanges changes = pending.Entry.Changes;
            int stillThere = changes.Added.Count(id => doc.GetElement(id.ToRevitElementId()) != null);
            int stillGone = changes.Deleted.Count(id => doc.GetElement(id.ToRevitElementId()) == null);
            if (stillThere + stillGone > 0)
            {
                Journal.ChangedOutside(pending.Document);
                throw new InvalidOperationException(
                    $"Revit undid an action, but the model doesn't match the state before '{pending.Entry.Command}': " +
                    $"{stillThere} added element(s) are still there and {stillGone} deleted element(s) didn't come back. Ask the user to check Revit's undo list.");
            }

            Journal.RemoveLast(pending.Document);
            return pending.Entry;
        }

        /// <summary>The next change that could be undone in the open model, or null.</summary>
        public static ChangeJournal.Entry NextUndo(UIApplication app)
        {
            Document doc = app.ActiveUIDocument?.Document;
            return doc == null ? null : Journal.Last(doc.GetHashCode());
        }

        private static ModelChanges Record(Document doc, Action work)
        {
            var changes = new ModelChanges();
            _recordingDocument = doc.GetHashCode();
            _recording = changes;
            try
            {
                work();
            }
            finally
            {
                _recording = null;
            }

            return changes;
        }

        private static void Subscribe(UIApplication app)
        {
            if (_subscribed)
            {
                return;
            }

            app.Application.DocumentChanged += OnDocumentChanged;
            app.Application.DocumentSynchronizedWithCentral += OnSynchronized;
            _subscribed = true;
        }

        private static void OnDocumentChanged(object sender, DocumentChangedEventArgs e)
        {
            int document = e.GetDocument().GetHashCode();
            if (_recording != null && document == _recordingDocument)
            {
                if (e.Operation == UndoOperation.TransactionCommitted)
                {
                    _recording.Add(Ids(e.GetAddedElementIds()), Ids(e.GetModifiedElementIds()), Ids(e.GetDeletedElementIds()));
                }

                return;
            }

            if (_pendingUndo != null && document == _pendingUndo.Document && e.Operation == UndoOperation.TransactionUndone)
            {
                _pendingUndo.Happened.Set();
                return;
            }

            Journal.ChangedOutside(document);
        }

        // Synchronizing empties Revit's undo list.
        private static void OnSynchronized(object sender, DocumentSynchronizedWithCentralEventArgs e)
        {
            if (e.Document != null)
            {
                Journal.ChangedOutside(e.Document.GetHashCode());
            }
        }

        private static string UndoName(string command) => $"AZAMCP: {command}";

        private static IEnumerable<long> Ids(IEnumerable<ElementId> ids) => ids.Select(id => id.GetValue());

        private static HashSet<long> AllIds(Document doc)
        {
            var ids = new HashSet<long>(Ids(new FilteredElementCollector(doc).WhereElementIsNotElementType().ToElementIds()));
            ids.UnionWith(Ids(new FilteredElementCollector(doc).WhereElementIsElementType().ToElementIds()));
            return ids;
        }

        /// <param name="doc">Null when the elements no longer exist.</param>
        private static ChangeSummary Summarize(Document doc, ICollection<long> ids) => new ChangeSummary
        {
            Count = ids.Count,
            ByCategory = doc == null
                ? null
                : ids.GroupBy(id => doc.GetElement(id.ToRevitElementId())?.Category?.Name ?? "(no category)")
                    .OrderByDescending(g => g.Count())
                    .ToDictionary(g => g.Key, g => g.Count()),
            Ids = ids.Take(MaxIds).ToList()
        };
    }
}
