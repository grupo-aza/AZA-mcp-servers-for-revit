using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Services.Parameters
{
    public sealed class ParameterChange
    {
        public long ElementId { get; set; }
        public string Parameter { get; set; }

        /// <summary>JSON null clears the value.</summary>
        public JToken Value { get; set; }
    }

    public sealed class ParameterResult
    {
        [JsonProperty("elementId")]
        public long ElementId { get; set; }

        [JsonProperty("parameter")]
        public string Parameter { get; set; }

        /// <summary>True only after the value was read back from the committed model and matched.</summary>
        [JsonProperty("written")]
        public bool Written { get; set; }

        [JsonProperty("before", NullValueHandling = NullValueHandling.Ignore)]
        public string Before { get; set; }

        [JsonProperty("after", NullValueHandling = NullValueHandling.Ignore)]
        public string After { get; set; }

        /// <summary>The project unit a plain number was taken to be in.</summary>
        [JsonProperty("unit", NullValueHandling = NullValueHandling.Ignore)]
        public string Unit { get; set; }

        [JsonProperty("note", NullValueHandling = NullValueHandling.Ignore)]
        public string Note { get; set; }

        [JsonProperty("error", NullValueHandling = NullValueHandling.Ignore)]
        public string Error { get; set; }
    }

    /// <summary>
    /// Writes parameter values, commits, and reads each one back. Changes that fail don't stop the others.
    /// </summary>
    public class SetElementParametersEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        private sealed class Item
        {
            public ParameterChange Change;
            public ParameterResult Result;
            public Parameter Target;

            /// <summary>
            /// The value asked for, in Revit's internal form. For text that Revit parsed, what it understood.
            /// </summary>
            public object Expected;
        }

        public List<ParameterChange> Changes { get; set; }

        public List<ParameterResult> Results { get; private set; }

        public List<string> Warnings { get; private set; }

        public void Execute(UIApplication app)
        {
            Document doc = app.ActiveUIDocument.Document;
            Warnings = new List<string>();
            List<Item> items = Changes
                .Select(c => new Item
                {
                    Change = c,
                    Result = new ParameterResult { ElementId = c.ElementId, Parameter = c.Parameter }
                })
                .ToList();
            Results = items.Select(i => i.Result).ToList();

            Resolve(doc, items);

            List<Item> pending = items.Where(i => i.Result.Error == null).ToList();
            if (pending.Count > 0 && !TryWrite(doc, pending))
            {
                // One bad value makes Revit reject the whole transaction, so find it by writing one at a time.
                foreach (Item item in pending)
                {
                    item.Result.Error = null;
                    TryWrite(doc, new List<Item> { item });
                }
            }

            foreach (Item item in pending.Where(i => i.Result.Error == null))
            {
                ReadBack(doc, item);
            }
        }

        private static void Resolve(Document doc, List<Item> items)
        {
            var seen = new HashSet<string>();
            foreach (Item item in items)
            {
                try
                {
                    Element element = doc.GetElement(item.Change.ElementId.ToRevitElementId())
                        ?? throw new ArgumentException("No element in this model has this id.");
                    Parameter target = ParameterFinder.Find(element, item.Change.Parameter);
                    if (target.IsReadOnly)
                    {
                        throw new ArgumentException(
                            "This parameter is read-only here: Revit calculates it, or a formula or another setting controls it.");
                    }

                    if (!seen.Add($"{item.Change.ElementId}/{target.Id.GetValue()}"))
                    {
                        throw new ArgumentException("This request already sets this parameter on this element.");
                    }

                    item.Target = target;
                    item.Result.Before = Display(target);
                    if (element is ElementType)
                    {
                        item.Result.Note = "This is a type, so every element of the type changes.";
                    }
                }
                catch (Exception ex)
                {
                    item.Result.Error = ex.Message;
                }
            }
        }

        /// <summary>
        /// Writes and commits the items. Returns false when Revit rolled the transaction back, with the reason
        /// in each item's error.
        /// </summary>
        private bool TryWrite(Document doc, List<Item> items)
        {
            var failures = new FailureCollector();
            using (Transaction transaction = failures.Start(doc, "AZAMCP: set parameters"))
            {
                foreach (Item item in items)
                {
                    try
                    {
                        Write(doc, item);
                    }
                    catch (Exception ex)
                    {
                        item.Result.Error = ex.Message;
                    }
                }

                if (transaction.Commit() == TransactionStatus.Committed)
                {
                    Warnings.AddRange(failures.Warnings.Except(Warnings));
                    return true;
                }
            }

            string reason = failures.Errors.Count > 0
                ? "Revit rejected the value: " + string.Join(" ", failures.Errors)
                : "Revit rolled the change back without giving a reason.";
            foreach (Item item in items.Where(i => i.Result.Error == null))
            {
                item.Result.Error = reason;
            }

            return false;
        }

        private static void Write(Document doc, Item item)
        {
            Parameter target = item.Target;
            JToken value = item.Change.Value;
            bool clear = value.Type == JTokenType.Null;
            bool accepted;

            switch (target.StorageType)
            {
                case StorageType.String:
                    string text = clear ? "" : value.Type == JTokenType.String ? value.Value<string>() : value.ToString(Formatting.None);
                    item.Expected = text;
                    accepted = target.Set(text);
                    break;

                case StorageType.ElementId:
                    ElementId id = clear ? ElementId.InvalidElementId : AsElementId(doc, value);
                    item.Expected = id.GetValue();
                    accepted = target.Set(id);
                    break;

                case StorageType.Integer when value.Type == JTokenType.Boolean || value.Type == JTokenType.Integer:
                    int whole = value.Type == JTokenType.Boolean ? (value.Value<bool>() ? 1 : 0) : value.Value<int>();
                    item.Expected = whole;
                    accepted = target.Set(whole);
                    break;

                case StorageType.Double when value.Type == JTokenType.Integer || value.Type == JTokenType.Float:
                    double number = ToInternal(target, value.Value<double>(), out string unit);
                    item.Result.Unit = unit;
                    item.Expected = number;
                    accepted = target.Set(number);
                    break;

                case StorageType.Integer when value.Type == JTokenType.String:
                case StorageType.Double when value.Type == JTokenType.String:
                    // Revit reads the text as if the user had typed it, units included.
                    if (!target.SetValueString(value.Value<string>()))
                    {
                        throw new ArgumentException(
                            $"Revit couldn't read '{value}' as a value for this parameter. It currently shows '{item.Result.Before}'." +
                            (target.StorageType == StorageType.Integer ? " For Yes/No parameters, send true or false." : ""));
                    }

                    item.Expected = Stored(target);
                    return;

                default:
                    throw new ArgumentException(clear
                        ? "This parameter holds a number, which can't be cleared; send a value."
                        : $"This parameter holds a {(target.StorageType == StorageType.Integer ? "whole number or Yes/No" : "number")}, so '{value}' doesn't fit.");
            }

            if (!accepted)
            {
                throw new InvalidOperationException("Revit refused the value.");
            }
        }

        private static ElementId AsElementId(Document doc, JToken value)
        {
            if (value.Type != JTokenType.Integer)
            {
                throw new ArgumentException("This parameter points to another element, such as a material or a level: send that element's id.");
            }

            ElementId id = value.Value<long>().ToRevitElementId();
            if (id != ElementId.InvalidElementId && id.GetValue() > 0 && doc.GetElement(id) == null)
            {
                throw new ArgumentException($"No element in this model has the id {value}.");
            }

            return id;
        }

        /// <summary>Reads the committed value and compares it with what was asked for.</summary>
        private static void ReadBack(Document doc, Item item)
        {
            Parameter current = doc.GetElement(item.Change.ElementId.ToRevitElementId())?.get_Parameter(item.Target.Definition);
            if (current == null)
            {
                item.Result.Error = "The element or the parameter no longer exists after the change.";
                return;
            }

            item.Result.After = Display(current);
            if (Same(item.Expected, Stored(current)))
            {
                item.Result.Written = true;
            }
            else
            {
                item.Result.Error = "Revit accepted the value but the model holds a different one, shown in 'after'. Another parameter or a constraint probably controls it.";
            }
        }

        private static object Stored(Parameter parameter)
        {
            switch (parameter.StorageType)
            {
                case StorageType.String: return parameter.AsString() ?? "";
                case StorageType.Integer: return parameter.AsInteger();
                case StorageType.Double: return parameter.AsDouble();
                case StorageType.ElementId: return parameter.AsElementId().GetValue();
                default: return null;
            }
        }

        private static bool Same(object expected, object actual) =>
            expected is double a && actual is double b
                ? Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(a))
                : expected is string c && actual is string d
                    ? c.Replace("\r\n", "\n").Replace('\r', '\n') == d.Replace("\r\n", "\n").Replace('\r', '\n')
                    : Equals(expected, actual);

        private static string Display(Parameter parameter) =>
            (parameter.StorageType == StorageType.String ? parameter.AsString() : parameter.AsValueString())
            ?? Stored(parameter)?.ToString();

        /// <summary>Takes a plain number to be in the unit the project displays for this parameter.</summary>
        private static double ToInternal(Parameter parameter, double value, out string unit)
        {
#if REVIT2022_OR_GREATER
            ForgeTypeId displayed;
#else
            DisplayUnitType displayed;
#endif
            try
            {
#if REVIT2022_OR_GREATER
                displayed = parameter.GetUnitTypeId();
#else
                displayed = parameter.DisplayUnitType;
#endif
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                // Plain numbers have no unit.
                unit = null;
                return value;
            }

            unit = LabelUtils
#if REVIT2022_OR_GREATER
                .GetLabelForUnit(displayed);
#else
                .GetLabelFor(displayed);
#endif
            return UnitUtils.ConvertToInternalUnits(value, displayed);
        }

        public bool WaitForCompletion(int timeoutMilliseconds = 10000) => throw new NotSupportedException();

        public string GetName() => "AZAMCP: set parameters";
    }
}
