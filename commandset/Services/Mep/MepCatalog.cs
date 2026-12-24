using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Plumbing;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Services.Mep
{
    /// <summary>Finds types and sizes, and lists the available ones when a request doesn't match.</summary>
    internal static class MepCatalog
    {
        private const double SizeToleranceMm = 0.5;

        /// <param name="what">What is being chosen, for the message, e.g. "pipe type".</param>
        public static T FindType<T>(Document doc, string what, long? id, string name) where T : ElementType
        {
            List<T> all = new FilteredElementCollector(doc).OfClass(typeof(T)).Cast<T>().OrderBy(t => t.Name).ToList();
            if (all.Count == 0)
            {
                throw new InvalidOperationException($"This model has no {what}. Load or create one in Revit first.");
            }

            List<T> matches = id.HasValue
                ? all.Where(t => t.Id.GetValue() == id.Value).ToList()
                : string.IsNullOrWhiteSpace(name)
                    ? all
                    : all.Where(t => Matches(t, name.Trim())).ToList();
            if (matches.Count == 1)
            {
                return matches[0];
            }

            string problem = id.HasValue ? $"{id} is not a {what} in this model."
                : string.IsNullOrWhiteSpace(name) ? $"Choose a {what}."
                : matches.Count == 0 ? $"No {what} is named '{name}'."
                : $"More than one {what} is named '{name}'.";
            throw new ArgumentException($"{problem} Available: {string.Join("; ", all.Select(Describe))}");
        }

        private static bool Matches(ElementType type, string name) =>
            string.Equals(type.Name, name, StringComparison.CurrentCultureIgnoreCase)
            || string.Equals($"{type.FamilyName}: {type.Name}", name, StringComparison.CurrentCultureIgnoreCase);

        private static string Describe(ElementType type) => $"{type.Id.GetValue()} = '{type.FamilyName}: {type.Name}'";

        /// <summary>The nominal diameters in feet this pipe type's segments offer.</summary>
        public static List<double> Sizes(Document doc, PipeType type)
        {
            RoutingPreferenceManager routing = type.RoutingPreferenceManager;
            var sizes = new List<double>();
            for (int i = 0; i < routing.GetNumberOfRules(RoutingPreferenceRuleGroupType.Segments); i++)
            {
                if (doc.GetElement(routing.GetRule(RoutingPreferenceRuleGroupType.Segments, i).MEPPartId) is Segment segment)
                {
                    sizes.AddRange(segment.GetSizes().Select(s => s.NominalDiameter));
                }
            }

            return sizes;
        }

        /// <summary>The nominal diameters in feet of this conduit type's standard.</summary>
        public static List<double> Sizes(Document doc, ConduitType type)
        {
            string standard = type.get_Parameter(BuiltInParameter.CONDUIT_STANDARD_TYPE_PARAM)?.AsValueString();
            var all = new List<double>();
            foreach (KeyValuePair<string, ConduitSizes> entry in ConduitSizeSettings.GetConduitSizeSettings(doc))
            {
                List<double> sizes = entry.Value.Select(s => s.NominalDiameter).ToList();
                if (entry.Key == standard)
                {
                    return sizes;
                }

                all.AddRange(sizes);
            }

            return all;
        }

        /// <summary>The catalogue size, in feet, for a diameter in mm.</summary>
        public static double MatchSize(List<double> sizes, double diameterMm, string typeName)
        {
            List<double> near = sizes
                .Where(s => Math.Abs(UnitConversion.ToMillimeters(s) - diameterMm) <= SizeToleranceMm)
                .OrderBy(s => Math.Abs(UnitConversion.ToMillimeters(s) - diameterMm))
                .ToList();
            if (near.Count > 0)
            {
                return near[0];
            }

            IEnumerable<string> available = sizes
                .Select(s => Math.Round(UnitConversion.ToMillimeters(s), 1))
                .Distinct()
                .OrderBy(s => s)
                .Select(s => s.ToString(System.Globalization.CultureInfo.InvariantCulture));
            throw new ArgumentException(
                $"'{typeName}' has no nominal diameter of {diameterMm} mm. Available, in mm: {string.Join(", ", available)}");
        }

        /// <summary>
        /// The level the segments belong to: the highest one at or below them, as for pipes under a ceiling, not
        /// the nearest one, which could be the floor above.
        /// </summary>
        public static Level FindLevel(Document doc, long? id, double lowestZ)
        {
            if (id.HasValue)
            {
                return doc.GetElement(id.Value.ToRevitElementId()) as Level
                    ?? throw new ArgumentException($"levelId {id} is not a level in this model.");
            }

            List<Level> levels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.ProjectElevation)
                .ToList();
            return levels.LastOrDefault(l => l.ProjectElevation <= lowestZ + 1e-6)
                ?? levels.FirstOrDefault()
                ?? throw new InvalidOperationException("The model has no levels.");
        }
    }
}
