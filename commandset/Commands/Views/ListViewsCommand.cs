using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Views
{
    public sealed class ListViewsRequest
    {
        public List<string> Include { get; set; }
        public string Search { get; set; }
        public int Limit { get; set; } = 200;
        public int StartIndex { get; set; }
    }

    /// <summary>Lists views and sheets, and the types and templates needed to create them.</summary>
    public class ListViewsCommand : ModelCommand<ListViewsRequest>
    {
        public override string CommandName => "list_views";

        public ListViewsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, ListViewsRequest request)
        {
            var result = new Dictionary<string, object>();
            foreach (string part in request.Include?.Count > 0 ? request.Include : new List<string> { "views", "sheets" })
            {
                var page = new Page<object>(List(doc, part, request.Search?.Trim()).ToList(), request.StartIndex, request.Limit);
                result[part] = new { total = page.Total, nextStart = page.NextStart, items = page.Items };
            }

            return result;
        }

        private static IEnumerable<object> List(Document doc, string part, string search)
        {
            bool Wanted(params string[] names) =>
                string.IsNullOrEmpty(search)
                || names.Any(n => n?.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0);

            switch (part)
            {
                case "views":
                    Dictionary<ElementId, List<object>> sheetsByView = SheetsByView(doc);
                    return All<View>(doc)
                        .Where(v => !v.IsTemplate && !(v is ViewSheet) && IsUserView(v) && Wanted(v.Name))
                        .OrderBy(v => v.ViewType.ToString()).ThenBy(v => v.Name)
                        .Select(v => new
                        {
                            id = v.Id.GetValue(),
                            name = v.Name,
                            type = v.ViewType.ToString(),
                            scale = v is ViewSchedule ? (int?)null : v.Scale,
                            level = v.GenLevel?.Name,
                            template = doc.GetElement(v.ViewTemplateId)?.Name,
                            onSheets = sheetsByView.TryGetValue(v.Id, out List<object> sheets) ? sheets : null
                        });

                case "sheets":
                    ILookup<ElementId, ScheduleSheetInstance> schedules = All<ScheduleSheetInstance>(doc)
                        .Where(s => !s.IsTitleblockRevisionSchedule)
                        .ToLookup(s => s.OwnerViewId);
                    return All<ViewSheet>(doc)
                        .Where(s => !s.IsTemplate && Wanted(s.SheetNumber, s.Name))
                        .OrderBy(s => s.SheetNumber).ThenBy(CollectionName)
                        .Select(s => new
                        {
                            id = s.Id.GetValue(),
                            number = s.SheetNumber,
                            name = s.Name,
                            collection = CollectionName(s),
                            views = s.GetAllViewports()
                                .Select(id => (Viewport)doc.GetElement(id))
                                .Select(p => new
                                {
                                    viewId = p.ViewId.GetValue(),
                                    name = doc.GetElement(p.ViewId).Name,
                                    center = PointMm.From(p.GetBoxCenter())
                                }),
                            schedules = schedules[s.Id].Select(i => new { viewId = i.ScheduleId.GetValue(), name = i.Name })
                        });

                case "templates":
                    return All<View>(doc)
                        .Where(v => v.IsTemplate && Wanted(v.Name))
                        .OrderBy(v => v.Name)
                        .Select(v => new { id = v.Id.GetValue(), name = v.Name, type = v.ViewType.ToString() });

                case "viewTypes":
                    return All<ViewFamilyType>(doc)
                        .Where(t => Wanted(t.Name, t.ViewFamily.ToString()))
                        .OrderBy(t => t.ViewFamily.ToString())
                        .Select(t => new { id = t.Id.GetValue(), name = t.Name, family = t.ViewFamily.ToString() });

                case "titleBlocks":
                    return new FilteredElementCollector(doc)
                        .OfClass(typeof(FamilySymbol))
                        .OfCategory(BuiltInCategory.OST_TitleBlocks)
                        .Cast<FamilySymbol>()
                        .Where(t => Wanted(t.Name, t.FamilyName))
                        .Select(t => new { id = t.Id.GetValue(), name = t.Name, family = t.FamilyName });

                case "levels":
                    return All<Level>(doc)
                        .Where(l => Wanted(l.Name))
                        .OrderBy(l => l.Elevation)
                        .Select(l => new
                        {
                            id = l.Id.GetValue(),
                            name = l.Name,
                            elevation = Math.Round(UnitConversion.ToMillimeters(l.Elevation), 1)
                        });

                default:
                    throw new ArgumentException($"'{part}' can't be listed. Use views, sheets, templates, viewTypes, titleBlocks or levels.");
            }
        }

        private static IEnumerable<T> All<T>(Document doc) where T : Element =>
            new FilteredElementCollector(doc).OfClass(typeof(T)).Cast<T>();

        private static bool IsUserView(View view)
        {
            switch (view.ViewType)
            {
                case ViewType.Undefined:
                case ViewType.Internal:
                case ViewType.ProjectBrowser:
                case ViewType.SystemBrowser:
                    return false;
                default:
                    return !(view is ViewSchedule schedule && (schedule.IsTitleblockRevisionSchedule || schedule.IsInternalKeynoteSchedule));
            }
        }

        /// <summary>Sheets in different collections can have the same number, so the number alone doesn't identify one.</summary>
        private static string CollectionName(ViewSheet sheet)
        {
#if REVIT2025_OR_GREATER
            return sheet.Document.GetElement(sheet.SheetCollectionId)?.Name;
#else
            return null;
#endif
        }

        private static Dictionary<ElementId, List<object>> SheetsByView(Document doc) =>
            All<Viewport>(doc).Select(p => new { View = p.ViewId, Sheet = p.SheetId })
                .Concat(All<ScheduleSheetInstance>(doc).Select(s => new { View = s.ScheduleId, Sheet = s.OwnerViewId }))
                .Where(p => doc.GetElement(p.Sheet) is ViewSheet)
                .GroupBy(p => p.View)
                .ToDictionary(g => g.Key, g => g
                    .Select(p => p.Sheet).Distinct()
                    .Select(id => (ViewSheet)doc.GetElement(id))
                    .Select(s => (object)new { id = s.Id.GetValue(), number = s.SheetNumber, collection = CollectionName(s) })
                    .ToList());
    }
}
