using Autodesk.Revit.DB;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Services.Parameters
{
    internal static class ParameterFinder
    {
        private const int MaxListed = 40;

        /// <summary>
        /// Finds one parameter by its name in Revit's language, its built-in name (ALL_MODEL_MARK) or its shared
        /// parameter GUID. Throws with the way forward when there is none, or more than one.
        /// </summary>
        public static Parameter Find(Element element, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Every change needs a parameter name.");
            }

            if (Guid.TryParse(name, out Guid guid))
            {
                return element.get_Parameter(guid) ?? throw NotFound(element, name);
            }

            // Enum.TryParse also accepts plain numbers, which are never a built-in name.
            if (!char.IsDigit(name[0]) && name[0] != '-' && Enum.TryParse(name, out BuiltInParameter builtIn))
            {
                return element.get_Parameter(builtIn) ?? throw NotFound(element, name);
            }

            List<Parameter> matches = ByName(element, name);
            if (matches.Count > 1)
            {
                // A shared or project parameter can repeat a built-in one's name; often only one can be written.
                List<Parameter> writable = matches.Where(p => !p.IsReadOnly).ToList();
                if (writable.Count != 1)
                {
                    throw new ArgumentException(
                        $"This element has {matches.Count} parameters named '{name}'. Send one of these instead of the name: " +
                        string.Join(", ", matches.Select(UniqueName)));
                }

                matches = writable;
            }

            return matches.FirstOrDefault() ?? throw NotFound(element, name);
        }

        private static List<Parameter> ByName(Element element, string name)
        {
            List<Parameter> all = element.Parameters.Cast<Parameter>().Where(p => p.Definition != null).ToList();
            List<Parameter> exact = all.Where(p => p.Definition.Name == name).ToList();
            return exact.Count > 0
                ? exact
                : all.Where(p => string.Equals(p.Definition.Name, name, StringComparison.CurrentCultureIgnoreCase)).ToList();
        }

        private static string UniqueName(Parameter parameter)
        {
            if (parameter.IsShared)
            {
                return parameter.GUID.ToString();
            }

            return parameter.Definition is InternalDefinition definition && definition.BuiltInParameter != BuiltInParameter.INVALID
                ? definition.BuiltInParameter.ToString()
                : $"(project parameter {parameter.Id.GetValue()}, which can only be told apart in Revit)";
        }

        private static ArgumentException NotFound(Element element, string name)
        {
            Element type = element.Document.GetElement(element.GetTypeId());
            if (type != null && ByName(type, name).Count > 0)
            {
                return new ArgumentException(
                    $"'{name}' belongs to the type, not to this element. To change it for every element of the type '{type.Name}', use elementId {type.Id.GetValue()}.");
            }

            List<string> writable = element.Parameters.Cast<Parameter>()
                .Where(p => p.Definition != null && !p.IsReadOnly)
                .Select(p => p.Definition.Name)
                .Distinct()
                .OrderBy(n => n, StringComparer.CurrentCulture)
                .ToList();
            return new ArgumentException(
                $"This element has no parameter '{name}'. It can be written in: {string.Join(", ", writable.Take(MaxListed))}" +
                (writable.Count > MaxListed ? $" and {writable.Count - MaxListed} more." : "."));
        }
    }
}
