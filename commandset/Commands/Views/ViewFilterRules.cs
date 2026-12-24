using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Services.Parameters;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    public sealed class ViewFilterRule
    {
        public string Parameter { get; set; }
        public string Operator { get; set; }
        public JToken Value { get; set; }
    }

    /// <summary>Turns the rules the AI gives into the filter Revit keeps.</summary>
    internal static class ViewFilterRules
    {
        private const int MaxListed = 80;

        /// <param name="any">Whether one met rule is enough. Otherwise all must be met.</param>
        public static ElementFilter Build(Document doc, ICollection<ElementId> categories, List<ViewFilterRule> rules, bool any)
        {
            List<ElementFilter> filters = rules.Select(r => (ElementFilter)new ElementParameterFilter(Rule(doc, categories, r))).ToList();
            return filters.Count == 1 ? filters[0]
                : any ? new LogicalOrFilter(filters)
                : (ElementFilter)new LogicalAndFilter(filters);
        }

        public static string NameOf(Document doc, ElementId parameterId)
        {
            if (parameterId.GetValue() > 0)
            {
                return doc.GetElement(parameterId)?.Name;
            }

            try
            {
                return LabelUtils.GetLabelFor((BuiltInParameter)parameterId.GetIntValue());
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                // A few built-in parameters have no name to show.
                return ((BuiltInParameter)parameterId.GetIntValue()).ToString();
            }
        }

        private static FilterRule Rule(Document doc, ICollection<ElementId> categories, ViewFilterRule rule)
        {
            ElementId parameter = Find(doc, categories, rule.Parameter);
            switch (rule.Operator)
            {
                case "hasValue": return ParameterFilterRuleFactory.CreateHasValueParameterRule(parameter);
                case "hasNoValue": return ParameterFilterRuleFactory.CreateHasNoValueParameterRule(parameter);
            }

            object value = FilterValue.Read(doc, categories, parameter, rule.Parameter, rule.Value);
            FilterRule result = value is string text ? TextRule(parameter, rule.Operator, text)
                : value is int whole ? WholeRule(parameter, rule.Operator, whole)
                : value is double number ? NumberRule(parameter, rule.Operator, number)
                : ElementRule(parameter, rule.Operator, (ElementId)value);
            return result ?? throw new ArgumentException($"'{rule.Operator}' doesn't work with '{rule.Parameter}'.");
        }

        private static ElementId Find(Document doc, ICollection<ElementId> categories, string name)
        {
            string wanted = (name ?? "").Trim();
            ICollection<ElementId> all = ParameterFilterUtilities.GetFilterableParametersInCommon(doc, categories);
            List<ElementId> matches = all
                .Where(id => string.Equals(NameOf(doc, id), wanted, StringComparison.CurrentCultureIgnoreCase)
                             || (id.GetValue() < 0 && ((BuiltInParameter)id.GetIntValue()).ToString() == wanted))
                .ToList();
            if (matches.Count == 1)
            {
                return matches[0];
            }

            if (matches.Count > 1)
            {
                throw new ArgumentException(
                    $"There are {matches.Count} parameters named '{wanted}'. Use the built-in name of one: " +
                    string.Join(", ", matches.Where(id => id.GetValue() < 0).Select(id => (BuiltInParameter)id.GetIntValue())) + ".");
            }

            List<string> names = all.Select(id => NameOf(doc, id)).Distinct().OrderBy(n => n, StringComparer.CurrentCulture).ToList();
            throw new ArgumentException(
                $"These categories can't be filtered by '{wanted}'. They can by: {string.Join("; ", names.Take(MaxListed))}" +
                (names.Count > MaxListed ? $"; and {names.Count - MaxListed} more." : "."));
        }

        private static FilterRule TextRule(ElementId parameter, string name, string value)
        {
            // Since Revit 2023, text is always compared without regard to case.
#if REVIT2023_OR_GREATER
            switch (name)
            {
                case "equals": return ParameterFilterRuleFactory.CreateEqualsRule(parameter, value);
                case "notEquals": return ParameterFilterRuleFactory.CreateNotEqualsRule(parameter, value);
                case "greater": return ParameterFilterRuleFactory.CreateGreaterRule(parameter, value);
                case "greaterOrEqual": return ParameterFilterRuleFactory.CreateGreaterOrEqualRule(parameter, value);
                case "less": return ParameterFilterRuleFactory.CreateLessRule(parameter, value);
                case "lessOrEqual": return ParameterFilterRuleFactory.CreateLessOrEqualRule(parameter, value);
                case "contains": return ParameterFilterRuleFactory.CreateContainsRule(parameter, value);
                case "notContains": return ParameterFilterRuleFactory.CreateNotContainsRule(parameter, value);
                case "beginsWith": return ParameterFilterRuleFactory.CreateBeginsWithRule(parameter, value);
                case "endsWith": return ParameterFilterRuleFactory.CreateEndsWithRule(parameter, value);
                default: return null;
            }
#else
            switch (name)
            {
                case "equals": return ParameterFilterRuleFactory.CreateEqualsRule(parameter, value, false);
                case "notEquals": return ParameterFilterRuleFactory.CreateNotEqualsRule(parameter, value, false);
                case "greater": return ParameterFilterRuleFactory.CreateGreaterRule(parameter, value, false);
                case "greaterOrEqual": return ParameterFilterRuleFactory.CreateGreaterOrEqualRule(parameter, value, false);
                case "less": return ParameterFilterRuleFactory.CreateLessRule(parameter, value, false);
                case "lessOrEqual": return ParameterFilterRuleFactory.CreateLessOrEqualRule(parameter, value, false);
                case "contains": return ParameterFilterRuleFactory.CreateContainsRule(parameter, value, false);
                case "notContains": return ParameterFilterRuleFactory.CreateNotContainsRule(parameter, value, false);
                case "beginsWith": return ParameterFilterRuleFactory.CreateBeginsWithRule(parameter, value, false);
                case "endsWith": return ParameterFilterRuleFactory.CreateEndsWithRule(parameter, value, false);
                default: return null;
            }
#endif
        }

        private static FilterRule WholeRule(ElementId parameter, string name, int value)
        {
            switch (name)
            {
                case "equals": return ParameterFilterRuleFactory.CreateEqualsRule(parameter, value);
                case "notEquals": return ParameterFilterRuleFactory.CreateNotEqualsRule(parameter, value);
                case "greater": return ParameterFilterRuleFactory.CreateGreaterRule(parameter, value);
                case "greaterOrEqual": return ParameterFilterRuleFactory.CreateGreaterOrEqualRule(parameter, value);
                case "less": return ParameterFilterRuleFactory.CreateLessRule(parameter, value);
                case "lessOrEqual": return ParameterFilterRuleFactory.CreateLessOrEqualRule(parameter, value);
                default: return null;
            }
        }

        private static FilterRule NumberRule(ElementId parameter, string name, double value)
        {
            // Values typed in mm are never exact in feet.
            const double tolerance = 1e-6;
            switch (name)
            {
                case "equals": return ParameterFilterRuleFactory.CreateEqualsRule(parameter, value, tolerance);
                case "notEquals": return ParameterFilterRuleFactory.CreateNotEqualsRule(parameter, value, tolerance);
                case "greater": return ParameterFilterRuleFactory.CreateGreaterRule(parameter, value, tolerance);
                case "greaterOrEqual": return ParameterFilterRuleFactory.CreateGreaterOrEqualRule(parameter, value, tolerance);
                case "less": return ParameterFilterRuleFactory.CreateLessRule(parameter, value, tolerance);
                case "lessOrEqual": return ParameterFilterRuleFactory.CreateLessOrEqualRule(parameter, value, tolerance);
                default: return null;
            }
        }

        private static FilterRule ElementRule(ElementId parameter, string name, ElementId value)
        {
            switch (name)
            {
                case "equals": return ParameterFilterRuleFactory.CreateEqualsRule(parameter, value);
                case "notEquals": return ParameterFilterRuleFactory.CreateNotEqualsRule(parameter, value);
                case "greater": return ParameterFilterRuleFactory.CreateGreaterRule(parameter, value);
                case "greaterOrEqual": return ParameterFilterRuleFactory.CreateGreaterOrEqualRule(parameter, value);
                case "less": return ParameterFilterRuleFactory.CreateLessRule(parameter, value);
                case "lessOrEqual": return ParameterFilterRuleFactory.CreateLessOrEqualRule(parameter, value);
                default: return null;
            }
        }
    }
}
