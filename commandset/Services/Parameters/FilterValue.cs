using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Services.Parameters
{
    /// <summary>
    /// Reads the value a schedule or view filter compares with. Revit wants it in the parameter's own form, which only
    /// an element that has the parameter tells: text, number, yes/no, or another element such as a level or a type.
    /// </summary>
    internal static class FilterValue
    {
        private const int MaxListed = 20;

        /// <returns>A string, int, double or ElementId.</returns>
        /// <param name="name">The parameter's name, for the messages.</param>
        public static object Read(Document doc, ICollection<ElementId> categories, ElementId parameterId, string name, JToken value)
        {
            if (value == null || value.Type == JTokenType.Null)
            {
                throw new ArgumentException($"The filter on '{name}' needs a value.");
            }

            StorageType storage = StorageType.None;
            var texts = new HashSet<string>();
            foreach (Parameter parameter in Parameters(doc, categories, parameterId))
            {
                storage = parameter.StorageType;
                switch (storage)
                {
                    case StorageType.String:
                        return AsText(value);

                    case StorageType.Double:
                        return IsNumber(value)
                            ? ParameterUnits.ToInternal(parameter, value.Value<double>(), out _)
                            : throw new ArgumentException($"'{name}' holds a number: send it in the project's unit, without the unit's name.");

                    case StorageType.Integer when value.Type == JTokenType.Boolean:
                        return value.Value<bool>() ? 1 : 0;

                    case StorageType.Integer when value.Type == JTokenType.Integer:
                        return value.Value<int>();

                    case StorageType.ElementId when value.Type == JTokenType.Integer:
                        return value.Value<long>().ToRevitElementId();
                }

                // What is left is a name, of an element or of an option, that some element should already show.
                string shown = parameter.AsValueString();
                if (string.Equals(shown, AsText(value).Trim(), StringComparison.CurrentCultureIgnoreCase))
                {
                    return storage == StorageType.ElementId ? parameter.AsElementId() : (object)parameter.AsInteger();
                }

                if (!string.IsNullOrEmpty(shown))
                {
                    texts.Add(shown);
                }
            }

            if (storage != StorageType.None)
            {
                throw new ArgumentException(
                    $"No element has '{value}' in '{name}'. " +
                    (texts.Count == 0 ? "It is empty in all of them." : $"Values in the model: {string.Join("; ", texts.OrderBy(t => t).Take(MaxListed))}."));
            }

            // Nothing in the model has the parameter yet. Text needs no more than that.
            return value.Type == JTokenType.String && IsText(doc, parameterId)
                ? AsText(value)
                : throw new ArgumentException($"No element has the parameter '{name}' yet, so its values can't be read. Create one first.");
        }

        private static bool IsNumber(JToken value) => value.Type == JTokenType.Integer || value.Type == JTokenType.Float;

        private static string AsText(JToken value) => value.Type == JTokenType.String ? value.Value<string>() : value.ToString();

        private static bool IsText(Document doc, ElementId parameterId) =>
            parameterId.GetValue() > 0
            || doc.get_TypeOfStorage((BuiltInParameter)parameterId.GetIntValue()) == StorageType.String;

        /// <summary>The parameter in each element that has it, or in its type.</summary>
        private static IEnumerable<Parameter> Parameters(Document doc, ICollection<ElementId> categories, ElementId parameterId)
        {
            Func<Element, Parameter> read;
            if (parameterId.GetValue() < 0)
            {
                var builtIn = (BuiltInParameter)parameterId.GetIntValue();
                read = e => e.get_Parameter(builtIn);
            }
            else
            {
                Definition definition = (doc.GetElement(parameterId) as ParameterElement)?.GetDefinition();
                read = e => definition == null ? null : e.get_Parameter(definition);
            }

            var filter = new ElementMulticategoryFilter(categories);
            return new FilteredElementCollector(doc).WherePasses(filter).WhereElementIsNotElementType()
                .Concat(new FilteredElementCollector(doc).WherePasses(filter).WhereElementIsElementType())
                .Select(read)
                .Where(p => p != null);
        }
    }
}
