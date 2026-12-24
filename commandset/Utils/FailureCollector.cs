using Autodesk.Revit.DB;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>
    /// Keeps Revit's failure messages for the reply instead of showing dialogs nobody may be there to answer.
    /// Warnings are accepted and reported. Errors roll the transaction back, rather than letting Revit fix them by
    /// deleting elements.
    /// </summary>
    public sealed class FailureCollector : IFailuresPreprocessor
    {
        public List<string> Warnings { get; } = new List<string>();

        public List<string> Errors { get; } = new List<string>();

        public FailureProcessingResult PreprocessFailures(FailuresAccessor failures)
        {
            foreach (FailureMessageAccessor failure in failures.GetFailureMessages())
            {
                bool isWarning = failure.GetSeverity() == FailureSeverity.Warning;
                List<string> list = isWarning ? Warnings : Errors;
                string text = failure.GetDescriptionText();
                if (!list.Contains(text))
                {
                    list.Add(text);
                }

                if (isWarning)
                {
                    failures.DeleteWarning(failure);
                }
            }

            return Errors.Count > 0 ? FailureProcessingResult.ProceedWithRollBack : FailureProcessingResult.Continue;
        }

        /// <summary>Starts a transaction that reports its failures here.</summary>
        public Transaction Start(Document doc, string name)
        {
            var transaction = new Transaction(doc, name);
            FailureHandlingOptions options = transaction.GetFailureHandlingOptions();
            options.SetFailuresPreprocessor(this);
            options.SetClearAfterRollback(true);
            transaction.SetFailureHandlingOptions(options);
            transaction.Start();
            return transaction;
        }
    }
}
