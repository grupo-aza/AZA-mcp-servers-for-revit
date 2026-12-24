using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Modify
{
    public sealed class TransformElementsRequest
    {
        public List<long> ElementIds { get; set; }
        public string Operation { get; set; }
        public PointMm Vector { get; set; }
        public int Copies { get; set; } = 1;
        public double? Angle { get; set; }
        public PointMm Center { get; set; }
        public PointMm AxisFrom { get; set; }
        public PointMm AxisTo { get; set; }
        public bool KeepOriginal { get; set; }
    }

    /// <summary>Moves, copies, rotates, mirrors, pins or unpins elements.</summary>
    public class TransformElementsCommand : ModelCommand<TransformElementsRequest>
    {
        private const int MaxNewElements = 2000;

        public override string CommandName => "transform_elements";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public TransformElementsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, TransformElementsRequest request)
        {
            CheckCount(request.ElementIds, "elementIds", 1000);
            List<ElementId> ids = ModelLookup.Elements(doc, request.ElementIds);
            var created = new List<ElementId>();
            Change(doc, $"{request.Operation} elements", () =>
            {
                switch (request.Operation)
                {
                    case "move":
                        RequireUnpinned(doc, ids);
                        ElementTransformUtils.MoveElements(doc, ids, Vector(request));
                        break;
                    case "copy":
                        Copy(doc, ids, request, created);
                        break;
                    case "rotate":
                        RequireUnpinned(doc, ids);
                        Rotate(doc, ids, request);
                        break;
                    case "mirror":
                        Mirror(doc, ids, request, created);
                        break;
                    case "pin":
                    case "unpin":
                        foreach (ElementId id in ids)
                        {
                            doc.GetElement(id).Pinned = request.Operation == "pin";
                        }

                        break;
                    default:
                        throw new ArgumentException($"'{request.Operation}' is not an operation of this tool.");
                }
            });

            return new
            {
                success = true,
                operation = request.Operation,
                elementCount = ids.Count,
                newElementIds = created.Where(id => doc.GetElement(id) != null).Select(id => id.GetValue())
            };
        }

        private static XYZ Vector(TransformElementsRequest request)
        {
            XYZ vector = request.Vector?.ToXyz();
            return vector != null && !vector.IsZeroLength()
                ? vector
                : throw new ArgumentException($"{request.Operation} needs a vector that isn't zero.");
        }

        private static void Copy(Document doc, List<ElementId> ids, TransformElementsRequest request, List<ElementId> created)
        {
            XYZ vector = Vector(request);
            if (request.Copies < 1 || request.Copies * ids.Count > MaxNewElements)
            {
                throw new ArgumentException($"copies must be at least 1, and make at most {MaxNewElements} new elements.");
            }

            // Every copy comes from the originals, so rounding doesn't add up along the row.
            for (int i = 1; i <= request.Copies; i++)
            {
                created.AddRange(ElementTransformUtils.CopyElements(doc, ids, vector * i));
            }
        }

        private static void Rotate(Document doc, List<ElementId> ids, TransformElementsRequest request)
        {
            double angle = request.Angle ?? throw new ArgumentException("rotate needs an angle.");
            XYZ center = request.Center?.ToXyz() ?? MiddleOf(doc, ids);
            ElementTransformUtils.RotateElements(doc, ids, Line.CreateBound(center, center + XYZ.BasisZ), angle * Math.PI / 180);
        }

        private static XYZ MiddleOf(Document doc, List<ElementId> ids)
        {
            // An element's insertion point is what users rotate a single one around.
            if (ids.Count == 1 && doc.GetElement(ids[0]).Location is LocationPoint location)
            {
                return location.Point;
            }

            List<BoundingBoxXYZ> boxes = ids.Select(id => doc.GetElement(id).get_BoundingBox(null)).Where(b => b != null).ToList();
            return boxes.Count > 0
                ? new XYZ(
                    (boxes.Min(b => b.Min.X) + boxes.Max(b => b.Max.X)) / 2,
                    (boxes.Min(b => b.Min.Y) + boxes.Max(b => b.Max.Y)) / 2,
                    boxes.Min(b => b.Min.Z))
                : throw new ArgumentException("These elements have no shape in the model, so give the center.");
        }

        private static void Mirror(Document doc, List<ElementId> ids, TransformElementsRequest request, List<ElementId> created)
        {
            if (request.AxisFrom == null || request.AxisTo == null)
            {
                throw new ArgumentException("mirror needs axisFrom and axisTo.");
            }

            XYZ from = request.AxisFrom.ToXyz();
            XYZ to = request.AxisTo.ToXyz();
            XYZ normal = new XYZ(to.X - from.X, to.Y - from.Y, 0).CrossProduct(XYZ.BasisZ);
            if (normal.IsZeroLength())
            {
                throw new ArgumentException("axisFrom and axisTo must be different points on the plan.");
            }

            if (!request.KeepOriginal)
            {
                RequireUnpinned(doc, ids);
            }

            if (!ElementTransformUtils.CanMirrorElements(doc, ids))
            {
                throw new InvalidOperationException("Revit can't mirror all of these elements.");
            }

            IList<ElementId> mirrored = ElementTransformUtils.MirrorElements(
                doc, ids, Plane.CreateByNormalAndOrigin(normal.Normalize(), from), request.KeepOriginal);
            created.AddRange(mirrored.Except(ids));
        }

        private static void RequireUnpinned(Document doc, List<ElementId> ids)
        {
            List<long> pinned = ids.Where(id => doc.GetElement(id).Pinned).Select(id => id.GetValue()).ToList();
            if (pinned.Count > 0)
            {
                throw new InvalidOperationException(
                    $"These elements are pinned, which someone may have done on purpose: {string.Join(", ", pinned.Take(20))}. Unpin them first only if the user agrees.");
            }
        }
    }
}
