using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>Finds what the AI refers to, and says what does exist when it isn't there.</summary>
    public static class ModelLookup
    {
        private const int MaxListed = 20;

        /// <param name="what">What the id should be, e.g. "a sheet".</param>
        public static T Get<T>(Document doc, long id, string what) where T : Element =>
            doc.GetElement(id.ToRevitElementId()) as T ?? throw new ArgumentException($"{id} is not {what} in this model.");

        public static List<ElementId> Elements(Document doc, IEnumerable<long> ids)
        {
            List<long> distinct = ids.Distinct().ToList();
            List<long> missing = distinct.Where(id => doc.GetElement(id.ToRevitElementId()) == null).ToList();
            return missing.Count == 0
                ? distinct.Select(id => id.ToRevitElementId()).ToList()
                : throw new ArgumentException($"These ids match no element in the model: {string.Join(", ", missing.Take(MaxListed))}.");
        }

        /// <summary>The view with this id, or the open one when there is no id.</summary>
        public static View ViewOrOpen(UIApplication app, long? viewId)
        {
            View view = viewId.HasValue
                ? Get<View>(app.ActiveUIDocument.Document, viewId.Value, "a view")
                : app.ActiveUIDocument.ActiveGraphicalView
                  ?? throw new InvalidOperationException("No drawing, 3D view or sheet is open. Give viewId.");
            return view.IsTemplate ? throw new ArgumentException($"'{view.Name}' is a view template, not a view.") : view;
        }

        /// <param name="nameOrId">A level's name as shown in Revit, or its id.</param>
        public static Level FindLevel(Document doc, string nameOrId)
        {
            List<Level> levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).ToList();
            return Match(levels, nameOrId, "level");
        }

        /// <summary>One element by id or by name. Throws, listing the options, when none or several match.</summary>
        public static T Match<T>(IReadOnlyCollection<T> options, string nameOrId, string what) where T : Element
        {
            string wanted = (nameOrId ?? "").Trim();
            T byId = options.FirstOrDefault(o => o.Id.GetValue().ToString() == wanted);
            if (byId != null)
            {
                return byId;
            }

            List<T> matches = options.Where(o => string.Equals(o.Name, wanted, StringComparison.CurrentCultureIgnoreCase)).ToList();
            if (matches.Count == 1)
            {
                return matches[0];
            }

            IEnumerable<T> listed = matches.Count > 1 ? matches : (IEnumerable<T>)options;
            throw new ArgumentException(
                (matches.Count > 1 ? $"More than one {what} is named '{wanted}'; give its id" : $"There is no {what} '{wanted}'") +
                $". Options: {Describe(listed)}.");
        }

        public static string Describe<T>(IEnumerable<T> elements) where T : Element
        {
            List<T> list = elements.ToList();
            return list.Count == 0
                ? "none"
                : string.Join("; ", list.Take(MaxListed).Select(e => $"{e.Id.GetValue()} = '{e.Name}'"))
                  + (list.Count > MaxListed ? $"; and {list.Count - MaxListed} more" : "");
        }

        /// <param name="name">The name shown in Revit, or the built-in one, e.g. "OST_Walls".</param>
        public static Category FindCategory(Document doc, string name)
        {
            string wanted = (name ?? "").Trim();
            if (wanted.StartsWith("OST_", StringComparison.OrdinalIgnoreCase)
                && Enum.TryParse(wanted, true, out BuiltInCategory builtIn))
            {
                return Category.GetCategory(doc, builtIn) ?? throw new ArgumentException($"This model has no category '{wanted}'.");
            }

            return doc.Settings.Categories.Cast<Category>()
                       .FirstOrDefault(c => string.Equals(c.Name, wanted, StringComparison.CurrentCultureIgnoreCase))
                   ?? throw new ArgumentException(
                       $"There is no category '{wanted}'. Use the name shown in Revit, or the built-in name, such as OST_Walls.");
        }
    }
}
