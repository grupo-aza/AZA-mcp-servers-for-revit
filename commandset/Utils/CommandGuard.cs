using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>
    /// While a command runs, keeps Revit from stopping on a window nobody may be there to answer. Failures of any
    /// transaction, including those in the AI's own code, and dialogs are answered here and reported to the AI.
    /// Used only on Revit's thread.
    /// </summary>
    public sealed class CommandGuard : IDisposable
    {
        private const int MaxListedIds = 10;

        private static bool _subscribed;
        private static CommandGuard _active;

        private readonly bool _answerDialogs;

        private CommandGuard(bool answerDialogs)
        {
            _answerDialogs = answerDialogs;
        }

        public sealed class AnsweredDialog
        {
            public string DialogId { get; set; }

            /// <summary>Null for Revit's own windows, which don't tell add-ins their text.</summary>
            public string Message { get; set; }

            /// <summary>Null when Revit accepted none, so the dialog was shown to the user.</summary>
            public string Answer { get; set; }
        }

        /// <summary>Revit accepted these and kept the change.</summary>
        public List<string> Warnings { get; } = new List<string>();

        /// <summary>Each made Revit roll a transaction back.</summary>
        public List<string> Errors { get; } = new List<string>();

        public List<AnsweredDialog> Dialogs { get; } = new List<AnsweredDialog>();

        public bool HasMessages => Warnings.Count + Errors.Count + Dialogs.Count > 0;

        /// <param name="answerDialogs">False for a command whose purpose is to show the user a dialog.</param>
        public static CommandGuard Begin(UIApplication app, bool answerDialogs)
        {
            if (!_subscribed)
            {
                app.Application.FailuresProcessing += OnFailuresProcessing;
                app.DialogBoxShowing += OnDialogBoxShowing;
                _subscribed = true;
            }

            _active = new CommandGuard(answerDialogs);
            return _active;
        }

        public void Dispose() => _active = null;

        /// <summary>
        /// Call before the command's changes are kept. Several commands don't check whether Revit committed their
        /// transaction, and would report success for a change that isn't in the model.
        /// </summary>
        public void ThrowIfRolledBack()
        {
            if (Errors.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Revit rejected the change, so the whole command was undone and nothing was changed. Reason: {string.Join(" | ", Errors)}");
            }
        }

        /// <summary>Adds what Revit said to the error, because its own words usually name the cause.</summary>
        public Exception Explain(Exception error)
        {
            List<string> said = Errors
                .Where(e => !error.Message.Contains(e))
                .Concat(Dialogs.Select(d =>
                    $"{(string.IsNullOrWhiteSpace(d.Message) ? d.DialogId : d.Message)} (answered: {d.Answer ?? "left open for the user"})"))
                .ToList();
            return said.Count == 0
                ? error
                : new InvalidOperationException($"{error.Message} While it ran, Revit said: {string.Join(" | ", said)}", error);
        }

        private static void OnFailuresProcessing(object sender, FailuresProcessingEventArgs e)
        {
            CommandGuard guard = _active;
            if (guard == null)
            {
                return;
            }

            FailuresAccessor failures = e.GetFailuresAccessor();
            FailureHandlingOptions options = failures.GetFailureHandlingOptions();

            // These commands already put the messages in their own reply.
            bool reported = options.GetFailuresPreprocessor() is FailureCollector;
            bool rejected = false;
            foreach (FailureMessageAccessor failure in failures.GetFailureMessages())
            {
                bool isWarning = failure.GetSeverity() == FailureSeverity.Warning;
                rejected |= !isWarning;
                if (!reported)
                {
                    List<string> list = isWarning ? guard.Warnings : guard.Errors;
                    string text = Describe(failure);
                    if (!list.Contains(text))
                    {
                        list.Add(text);
                    }
                }

                if (isWarning)
                {
                    failures.DeleteWarning(failure);
                }
            }

            if (rejected)
            {
                // Otherwise Revit shows the errors in a dialog after rolling back.
                options.SetClearAfterRollback(true);
                failures.SetFailureHandlingOptions(options);
                e.SetProcessingResult(FailureProcessingResult.ProceedWithRollBack);
            }
        }

        private static string Describe(FailureMessageAccessor failure)
        {
            string text = failure.GetDescriptionText();
            List<long> ids = failure.GetFailingElementIds().Select(id => id.GetValue()).ToList();
            if (ids.Count > 0)
            {
                text += $" (elements: {string.Join(", ", ids.Take(MaxListedIds))}{(ids.Count > MaxListedIds ? $" and {ids.Count - MaxListedIds} more" : "")})";
            }

            // What the button in Revit's error window would have done, e.g. "Unjoin Elements".
            if (failure.GetSeverity() != FailureSeverity.Warning && failure.HasResolutions())
            {
                text += $" (Revit would offer: {failure.GetDefaultResolutionCaption()})";
            }

            return text;
        }

        private static void OnDialogBoxShowing(object sender, DialogBoxShowingEventArgs e)
        {
            CommandGuard guard = _active;
            if (guard == null || !guard._answerDialogs)
            {
                return;
            }

            IEnumerable<int> answers = e is MessageBoxShowingEventArgs box
                ? new[] { DialogAnswers.ForMessageBox(box.DialogType) }
                : DialogAnswers.ForTaskDialog;
            int? accepted = answers.Where(e.OverrideResult).Select(a => (int?)a).FirstOrDefault();
            guard.Dialogs.Add(new AnsweredDialog
            {
                DialogId = e.DialogId,
                Message = (e as TaskDialogShowingEventArgs)?.Message ?? (e as MessageBoxShowingEventArgs)?.Message,
                Answer = accepted.HasValue ? DialogAnswers.Name(accepted.Value) : null
            });
        }
    }
}
