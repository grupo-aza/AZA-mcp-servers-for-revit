using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Annotation
{
    public sealed class CreateFilledRegionsRequest
    {
        public long? ViewId { get; set; }
        public List<NewRegion> Regions { get; set; }
    }

    public sealed class NewRegion
    {
        public List<PointMm> Boundary { get; set; }
        public List<List<PointMm>> Holes { get; set; }
        public long? TypeId { get; set; }
    }

    public class CreateFilledRegionsCommand : ModelCommand<CreateFilledRegionsRequest>
    {
        public override string CommandName => "create_filled_regions";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateFilledRegionsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateFilledRegionsRequest request)
        {
            CheckCount(request.Regions, "regions", 100);
            View view = ModelLookup.ViewOrOpen(app, doc, request.ViewId);
            var plane = new ViewPlane(view);
            List<FilledRegion> created = null;
            Change(doc, "Create filled regions", () => created = ForEach(request.Regions, "Region", r => Draw(doc, view, plane, r)));
            return new
            {
                success = true,
                view = new { id = view.Id.GetValue(), name = view.Name },
                regions = created.Select(r => new { id = r.Id.GetValue(), type = doc.GetElement(r.GetTypeId())?.Name })
            };
        }

        private static FilledRegion Draw(Document doc, View view, ViewPlane plane, NewRegion request)
        {
            ElementId type = request.TypeId.HasValue
                ? ModelLookup.Get<FilledRegionType>(doc, request.TypeId.Value, "a filled region type").Id
                : doc.GetDefaultElementTypeId(ElementTypeGroup.FilledRegionType);
            if (!(doc.GetElement(type) is FilledRegionType))
            {
                type = new FilteredElementCollector(doc).OfClass(typeof(FilledRegionType)).FirstElementId();
            }

            List<CurveLoop> loops = new[] { request.Boundary }
                .Concat(request.Holes ?? new List<List<PointMm>>())
                .Select(points => points?.Count >= 3
                    ? CurveLoop.Create(plane.Path(points, true, doc.Application.ShortCurveTolerance).Cast<Curve>().ToList())
                    : throw new ArgumentException("The boundary and each hole need at least three points."))
                .ToList();
            return FilledRegion.Create(doc, type, view.Id, loops);
        }
    }
}
