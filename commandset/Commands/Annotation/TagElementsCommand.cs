using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Annotation
{
    public sealed class TagElementsRequest
    {
        public List<long> ElementIds { get; set; }
        public long? ViewId { get; set; }
        public long? TagTypeId { get; set; }
        public bool Leader { get; set; }
        public bool Vertical { get; set; }

        /// <summary>From the element's middle, to the right and up in the view, in mm of the model.</summary>
        public double OffsetRight { get; set; }

        public double OffsetUp { get; set; }

        /// <summary>Tags elements that already have a tag in the view too.</summary>
        public bool TagAgain { get; set; }
    }

    /// <summary>Tags elements of any category. Elements that can't be tagged are reported and don't stop the others.</summary>
    public class TagElementsCommand : ModelCommand<TagElementsRequest>
    {
        public override string CommandName => "tag_elements";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public TagElementsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, TagElementsRequest request)
        {
            CheckCount(request.ElementIds, "elementIds", 1000);
            View view = ModelLookup.ViewOrOpen(app, doc, request.ViewId);
            List<ElementId> ids = ModelLookup.Elements(doc, request.ElementIds);
            FamilySymbol type = request.TagTypeId.HasValue
                ? ModelLookup.Get<FamilySymbol>(doc, request.TagTypeId.Value, "a tag type")
                : null;
            HashSet<long> alreadyTagged = request.TagAgain ? new HashSet<long>() : TaggedIn(doc, view);

            var tagged = new List<object>();
            var skipped = new List<object>();
            Change(doc, "Tag elements", () =>
            {
                if (type != null && !type.IsActive)
                {
                    type.Activate();
                }

                foreach (ElementId id in ids)
                {
                    long elementId = id.GetValue();
                    if (alreadyTagged.Contains(elementId))
                    {
                        skipped.Add(new { elementId, reason = "It already has a tag in this view." });
                        continue;
                    }

                    try
                    {
                        tagged.Add(new { elementId, tagId = Tag(doc, view, doc.GetElement(id), type, request).GetValue() });
                    }
                    catch (Exception ex) when (ex is ArgumentException || ex is Autodesk.Revit.Exceptions.ApplicationException)
                    {
                        skipped.Add(new { elementId, reason = ex.Message });
                    }
                }
            });

            return new
            {
                success = tagged.Count > 0 || skipped.Count == 0,
                message = $"{tagged.Count} element(s) tagged in '{view.Name}', {skipped.Count} skipped.",
                tagged,
                skipped
            };
        }

        private static ElementId Tag(Document doc, View view, Element element, FamilySymbol type, TagElementsRequest request)
        {
            BoundingBoxXYZ box = element.get_BoundingBox(view)
                ?? throw new ArgumentException($"It isn't visible in '{view.Name}'.");
            XYZ head = Middle(element, box)
                + view.RightDirection * (request.OffsetRight / 304.8)
                + view.UpDirection * (request.OffsetUp / 304.8);

            if (element is Room room)
            {
                RoomTag tag = doc.Create.NewRoomTag(new LinkElementId(room.Id), new UV(head.X, head.Y), view.Id)
                    ?? throw new ArgumentException("Revit can't tag this room here.");
                if (type != null)
                {
                    tag.ChangeTypeId(type.Id);
                }

                tag.HasLeader = request.Leader;
                return tag.Id;
            }

            var reference = new Reference(element);
            TagOrientation orientation = request.Vertical ? TagOrientation.Vertical : TagOrientation.Horizontal;
            return type == null
                ? IndependentTag.Create(doc, view.Id, reference, request.Leader, TagMode.TM_ADDBY_CATEGORY, orientation, head).Id
                : IndependentTag.Create(doc, type.Id, view.Id, reference, request.Leader, orientation, head).Id;
        }

        private static XYZ Middle(Element element, BoundingBoxXYZ box)
        {
            switch (element.Location)
            {
                case LocationCurve line when line.Curve.IsBound: return line.Curve.Evaluate(0.5, true);
                case LocationPoint point when element is Room: return point.Point;
                default: return (box.Min + box.Max) / 2;
            }
        }

        private static HashSet<long> TaggedIn(Document doc, View view)
        {
            var ids = new HashSet<long>();
            foreach (Element element in new FilteredElementCollector(doc, view.Id).WhereElementIsNotElementType())
            {
                if (element is IndependentTag tag)
                {
#if REVIT2022_OR_GREATER
                    ids.UnionWith(tag.GetTaggedLocalElementIds().Select(id => id.GetValue()));
#else
                    ids.Add(tag.TaggedLocalElementId.GetValue());
#endif
                }
                else if (element is RoomTag roomTag && roomTag.Room != null)
                {
                    ids.Add(roomTag.Room.Id.GetValue());
                }
            }

            return ids;
        }
    }
}
