using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Commands
{
    /// <summary>
    /// Base for commands whose work is one method on Revit's thread, so they don't need an event handler class each.
    /// </summary>
    /// <typeparam name="TRequest">What the tool sends. Property names match without regard to case.</typeparam>
    public abstract class ModelCommand<TRequest> : RevitCommandBase where TRequest : class, new()
    {
        private static readonly JsonSerializer CamelCaseNames = new JsonSerializer
        {
            ContractResolver = new DefaultContractResolver
            {
                NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false }
            }
        };

        private readonly object _executionLock = new object();

        protected ModelCommand(UIApplication uiApp)
            : base(new WorkHandler(), uiApp)
        {
        }

        /// <summary>Runs on Revit's thread. Whatever it throws undoes the whole command and reaches the AI.</summary>
        /// <param name="app">Null in the integration tests, which have models but no Revit window.</param>
        protected abstract object Run(UIApplication app, Document doc, TRequest request);

        /// <summary>For the integration tests: the command's work on a model, without the connection or Revit's window.</summary>
        internal JToken RunOn(Document doc, TRequest request) => ToJson(Run(null, doc, request));

        public override object Execute(JObject parameters, string requestId)
        {
            TRequest request = parameters?.ToObject<TRequest>() ?? new TRequest();
            lock (_executionLock)
            {
                var handler = (WorkHandler)Handler;
                handler.Name = CommandName;
                handler.Work = app => ToJson(Run(
                    app, app.ActiveUIDocument?.Document ?? throw new InvalidOperationException("No model is open in Revit."), request));
                RaiseAndWaitForCompletion(30000);
                return handler.Result;
            }
        }

        /// <summary>Results may still read the model while they are listed, so do it on Revit's thread, with the model open.</summary>
        protected static JToken ToJson(object result) => result == null ? null : JToken.FromObject(result, CamelCaseNames);

        /// <summary>Failures and rolled back commits are reported by <see cref="CommandGuard"/>.</summary>
        protected static void Change(Document doc, string name, Action work)
        {
            using (var transaction = new Transaction(doc, name))
            {
                transaction.Start();
                work();
                TransactionStatus status = transaction.Commit();
                if (status != TransactionStatus.Committed)
                {
                    throw new InvalidOperationException($"Revit didn't accept the change (status {status}), so nothing was changed.");
                }
            }
        }

        /// <summary>Runs the work for each item and says which one failed.</summary>
        protected static List<TResult> ForEach<TItem, TResult>(IReadOnlyList<TItem> items, string what, Func<TItem, TResult> work)
        {
            var results = new List<TResult>();
            for (int i = 0; i < items.Count; i++)
            {
                try
                {
                    results.Add(work(items[i]));
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"{what} {i + 1} of {items.Count}: {ex.Message} Nothing was changed.", ex);
                }
            }

            return results;
        }

        protected static void CheckCount<T>(ICollection<T> items, string name, int max)
        {
            if (items == null || items.Count == 0)
            {
                throw new ArgumentException($"{name} must have at least one item.");
            }

            if (items.Count > max)
            {
                throw new ArgumentException($"Send at most {max} {name} at a time; this request has {items.Count}.");
            }
        }

        private sealed class WorkHandler : IExternalEventHandler, IWaitableExternalEventHandler
        {
            public string Name { get; set; } = "AZAMCP";

            public Func<UIApplication, object> Work { get; set; }

            public object Result { get; private set; }

            public void Execute(UIApplication app)
            {
                Result = null;
                Result = Work(app);
            }

            public string GetName() => Name;

            // RevitCommandBase waits by itself.
            public bool WaitForCompletion(int timeoutMilliseconds) => throw new NotSupportedException();
        }
    }
}
