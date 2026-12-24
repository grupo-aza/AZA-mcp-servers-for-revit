using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Services.Parameters;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Parameters
{
    public class SetElementParametersCommand : RevitCommandBase
    {
        private const int MaxChanges = 500;

        private readonly object _executionLock = new object();

        private SetElementParametersEventHandler _handler => (SetElementParametersEventHandler)Handler;

        public override string CommandName => "set_element_parameters";

        protected override ModelAccess GetModelAccess(JObject parameters) => ModelAccess.Changes;

        public SetElementParametersCommand(UIApplication uiApp)
            : base(new SetElementParametersEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            List<ParameterChange> changes = (parameters?["changes"] as JArray)?
                .Select(c => new ParameterChange
                {
                    ElementId = c["elementId"]?.Value<long?>() ?? throw new ArgumentException("Every change needs an elementId."),
                    Parameter = c["parameter"]?.Value<string>()?.Trim(),
                    Value = c["value"] ?? throw new ArgumentException("Every change needs a value; use null to clear it.")
                })
                .ToList();
            if (changes == null || changes.Count == 0)
            {
                throw new ArgumentException("changes must have at least one item.");
            }

            if (changes.Count > MaxChanges)
            {
                throw new ArgumentException($"Send at most {MaxChanges} changes at a time; this request has {changes.Count}.");
            }

            lock (_executionLock)
            {
                SetElementParametersEventHandler handler = _handler;
                handler.Changes = changes;
                RaiseAndWaitForCompletion(30000);

                int written = handler.Results.Count(r => r.Written);
                return new
                {
                    success = written == handler.Results.Count,
                    message = written == handler.Results.Count
                        ? $"All {written} value(s) were written and read back."
                        : $"{written} of {handler.Results.Count} value(s) were written and read back. The others failed; see 'error' in each.",
                    results = handler.Results,
                    warnings = handler.Warnings
                };
            }
        }
    }
}
