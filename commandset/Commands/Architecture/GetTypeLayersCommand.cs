using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    public sealed class GetTypeLayersRequest
    {
        /// <summary>Types, or elements whose types are wanted.</summary>
        public List<long> Ids { get; set; }
    }

    public class GetTypeLayersCommand : ModelCommand<GetTypeLayersRequest>
    {
        public override string CommandName => "get_type_layers";

        public GetTypeLayersCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, GetTypeLayersRequest request)
        {
            CheckCount(request.Ids, "ids", 200);
            return new
            {
                types = ModelLookup.Elements(doc, request.Ids)
                    .Select(doc.GetElement)
                    .Select(e => e as HostObjAttributes ?? doc.GetElement(e.GetTypeId()) as HostObjAttributes
                        ?? throw new ArgumentException($"'{e.Name}' ({e.Id.GetValue()}) is not a wall, floor, roof or ceiling, nor a type of one."))
                    .GroupBy(t => t.Id)
                    .Select(g => TypeLayers.Describe(g.First()))
                    .ToList()
            };
        }
    }
}
