using Autodesk.Revit.DB;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>The plain types used for walls and floors when the AI gives only a thickness.</summary>
    internal static class BasicTypes
    {
        // Generic types in Revit's templates, in Portuguese, English, Spanish, Italian, French and Chinese.
        private static readonly string[] Generic = { "Genéric", "Generic", "Générique", "常规" };

        /// <param name="thickness">In feet.</param>
        public static string GenericName(double thickness) =>
            $"Genérico - {Math.Round(UnitConversion.ToMillimeters(thickness), 1).ToString(System.Globalization.CultureInfo.InvariantCulture)} mm";

        /// <summary>A generic type to copy, or any other. Null when there is none.</summary>
        public static T PreferGeneric<T>(IReadOnlyCollection<T> types) where T : ElementType =>
            types.FirstOrDefault(t => Generic.Any(g => t.Name.IndexOf(g, StringComparison.CurrentCultureIgnoreCase) >= 0))
            ?? types.FirstOrDefault();
    }
}
