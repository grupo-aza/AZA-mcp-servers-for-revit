using Autodesk.Revit.DB;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Annotation
{
    internal static class DetailLines
    {
        public static List<GraphicsStyle> Styles(Document doc) =>
            Category.GetCategory(doc, BuiltInCategory.OST_Lines).SubCategories.Cast<Category>()
                .Select(c => c.GetGraphicsStyle(GraphicsStyleType.Projection))
                .Where(s => s != null)
                .ToList();

        /// <param name="nameOrId">The style's name as shown in Revit, or its id.</param>
        public static GraphicsStyle FindStyle(Document doc, string nameOrId)
        {
            List<GraphicsStyle> styles = Styles(doc);
            string wanted = nameOrId.Trim();
            return styles.FirstOrDefault(s => s.Id.GetValue().ToString() == wanted)
                   ?? styles.FirstOrDefault(s => string.Equals(s.GraphicsStyleCategory.Name, wanted, StringComparison.CurrentCultureIgnoreCase))
                   ?? throw new ArgumentException(
                       $"There is no line style '{wanted}'. Options: {string.Join("; ", styles.Select(s => s.GraphicsStyleCategory.Name).Take(40))}.");
        }
    }
}
