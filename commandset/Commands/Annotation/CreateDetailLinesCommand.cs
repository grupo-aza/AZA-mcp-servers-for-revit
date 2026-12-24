using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Annotation
{
    public sealed class CreateDetailLinesRequest
    {
        public long? ViewId { get; set; }
        public List<DetailPath> Paths { get; set; }
    }

    public sealed class DetailPath
    {
        public List<PointMm> Points { get; set; }
        public bool Closed { get; set; }
        public string LineStyle { get; set; }
    }

    public class CreateDetailLinesCommand : ModelCommand<CreateDetailLinesRequest>
    {
        public override string CommandName => "create_detail_lines";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateDetailLinesCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateDetailLinesRequest request)
        {
            CheckCount(request.Paths, "paths", 200);
            View view = ModelLookup.ViewOrOpen(app, doc, request.ViewId);
            var plane = new ViewPlane(view);
            List<List<long>> created = null;
            Change(doc, "Create detail lines", () => created = ForEach(request.Paths, "Path", path => Draw(doc, view, plane, path)));
            return new { success = true, view = new { id = view.Id.GetValue(), name = view.Name }, paths = created.Select(ids => new { lineIds = ids }) };
        }

        private static List<long> Draw(Document doc, View view, ViewPlane plane, DetailPath path)
        {
            if (path.Points == null || path.Points.Count < 2)
            {
                throw new ArgumentException("A path needs at least two points.");
            }

            GraphicsStyle style = string.IsNullOrWhiteSpace(path.LineStyle) ? null : DetailLines.FindStyle(doc, path.LineStyle);
            var ids = new List<long>();
            foreach (Line line in plane.Path(path.Points, path.Closed, doc.Application.ShortCurveTolerance))
            {
                DetailCurve curve = doc.Create.NewDetailCurve(view, line);
                if (style != null)
                {
                    curve.LineStyle = style;
                }

                ids.Add(curve.Id.GetValue());
            }

            return ids;
        }
    }
}
