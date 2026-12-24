using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    public sealed class CheckStairsRequest
    {
        /// <summary>Without any, every stair in the model.</summary>
        public List<long> StairIds { get; set; }

        public StairLimits Limits { get; set; }
    }

    public class CheckStairsCommand : ModelCommand<CheckStairsRequest>
    {
        public override string CommandName => "check_stairs";

        public CheckStairsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CheckStairsRequest request)
        {
            List<ElementId> all = request.StairIds?.Count > 0
                ? ModelLookup.Elements(doc, request.StairIds)
                : new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Stairs).WhereElementIsNotElementType().ToElementIds().ToList();
            var limits = request.Limits ?? new StairLimits();
            List<Stairs> readable = all.Select(id => doc.GetElement(id)).OfType<Stairs>().ToList();
            return new
            {
                limits,
                stairs = readable.Select(s => StairReport.Describe(s, limits)).ToList(),

                // Made by sketch in old versions, or modeled in place.
                notChecked = all.Except(readable.Select(s => s.Id)).Select(id => id.GetValue()).ToList()
            };
        }
    }
}
