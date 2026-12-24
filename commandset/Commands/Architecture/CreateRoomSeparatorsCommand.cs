using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    public sealed class CreateRoomSeparatorsRequest
    {
        public long? ViewId { get; set; }
        public List<PointPath> Lines { get; set; }
    }

    /// <summary>Draws the lines that divide a space into rooms where there is no wall.</summary>
    public class CreateRoomSeparatorsCommand : ModelCommand<CreateRoomSeparatorsRequest>
    {
        public override string CommandName => "create_room_separators";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateRoomSeparatorsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateRoomSeparatorsRequest request)
        {
            CheckCount(request.Lines, "lines", 200);
            if (!(ModelLookup.ViewOrOpen(app, doc, request.ViewId) is ViewPlan view) || view.GenLevel == null || view.ViewType == ViewType.AreaPlan)
            {
                throw new ArgumentException("Room separation lines are drawn in a floor or ceiling plan. Give the viewId of one of the level.");
            }

            var created = new List<ModelCurve>();
            Change(doc, "Create room separation lines", () =>
            {
                SketchPlane plane = SketchPlane.Create(doc, view.GenLevel.Id);
                ForEach(request.Lines, "Line", path =>
                {
                    CurveArray curves = PlanLines.ToArray(PlanLines.Flat(doc, path, view.GenLevel.ProjectElevation));
                    created.AddRange(doc.Create.NewRoomBoundaryLines(plane, curves, view).Cast<ModelCurve>());
                    return true;
                });
            });

            return new
            {
                success = true,
                level = view.GenLevel.Name,
                ids = created.Select(c => c.Id.GetValue()),
                rooms = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).OfType<SpatialElement>()
                    .Where(r => r.LevelId == view.GenLevel.Id && r.Location != null)
                    .Select(r => new
                    {
                        id = r.Id.GetValue(), number = r.Number, name = r.Name, area = Math.Round(UnitConversion.ToSquareMeters(r.Area), 2)
                    })
            };
        }
    }
}
