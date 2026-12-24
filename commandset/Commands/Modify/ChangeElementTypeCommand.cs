using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Modify
{
    public sealed class ChangeElementTypeRequest
    {
        public List<long> ElementIds { get; set; }
        public long TypeId { get; set; }
    }

    public class ChangeElementTypeCommand : ModelCommand<ChangeElementTypeRequest>
    {
        public override string CommandName => "change_element_type";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public ChangeElementTypeCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, ChangeElementTypeRequest request)
        {
            CheckCount(request.ElementIds, "elementIds", 1000);
            List<ElementId> ids = ModelLookup.Elements(doc, request.ElementIds);
            var type = ModelLookup.Get<ElementType>(doc, request.TypeId, "a type");
            List<Changed> results = null;
            Change(doc, "Change type", () => results = ForEach(ids, "Element", id => ChangeType(doc, id, type)));
            return new { success = true, type = new { id = type.Id.GetValue(), name = type.Name, family = type.FamilyName }, elements = results };
        }

        private sealed class Changed
        {
            public long ElementId { get; set; }

            public string PreviousType { get; set; }

            /// <summary>Set when Revit had to replace the element with a new one.</summary>
            public long? NewElementId { get; set; }
        }

        private static Changed ChangeType(Document doc, ElementId id, ElementType type)
        {
            Element element = doc.GetElement(id);
            if (!element.IsValidType(type.Id))
            {
                List<ElementType> valid = element.GetValidTypes().Select(t => doc.GetElement(t)).OfType<ElementType>().ToList();
                throw new ArgumentException(
                    $"Element {id.GetValue()} ({element.Category?.Name}) can't have the type '{type.Name}'. Its options: {ModelLookup.Describe(valid)}.");
            }

            if (type is FamilySymbol symbol && !symbol.IsActive)
            {
                symbol.Activate();
            }

            string previous = doc.GetElement(element.GetTypeId())?.Name;
            ElementId replacement = element.ChangeTypeId(type.Id);
            return new Changed
            {
                ElementId = id.GetValue(),
                PreviousType = previous,
                NewElementId = replacement == ElementId.InvalidElementId ? (long?)null : replacement.GetValue()
            };
        }
    }
}
