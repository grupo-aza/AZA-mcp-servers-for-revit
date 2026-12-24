using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Modify
{
    public sealed class JoinElementsRequest
    {
        public string Operation { get; set; }
        public List<ElementPair> Pairs { get; set; }
    }

    public sealed class ElementPair
    {
        public long First { get; set; }
        public long Second { get; set; }
    }

    /// <summary>Joins or unjoins the geometry of pairs of elements, or switches which one cuts the other.</summary>
    public class JoinElementsCommand : ModelCommand<JoinElementsRequest>
    {
        public override string CommandName => "join_elements";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public JoinElementsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, JoinElementsRequest request)
        {
            CheckCount(request.Pairs, "pairs", 500);
            List<bool> changed = null;
            Change(doc, $"{request.Operation} geometry", () =>
                changed = ForEach(request.Pairs, "Pair", pair => Apply(doc, pair, request.Operation)));
            return new
            {
                success = true,
                changedPairs = changed.Count(c => c),
                alreadyAsAsked = request.Pairs.Where((_, i) => !changed[i]).Select(p => new { first = p.First, second = p.Second })
            };
        }

        /// <returns>False when there was nothing to do.</returns>
        private static bool Apply(Document doc, ElementPair pair, string operation)
        {
            var first = ModelLookup.Get<Element>(doc, pair.First, "an element");
            var second = ModelLookup.Get<Element>(doc, pair.Second, "an element");
            bool joined = JoinGeometryUtils.AreElementsJoined(doc, first, second);
            switch (operation)
            {
                case "join":
                    if (!joined)
                    {
                        JoinGeometryUtils.JoinGeometry(doc, first, second);
                    }

                    return !joined;
                case "unjoin":
                    if (joined)
                    {
                        JoinGeometryUtils.UnjoinGeometry(doc, first, second);
                    }

                    return joined;
                case "firstCuts":
                    if (!joined)
                    {
                        JoinGeometryUtils.JoinGeometry(doc, first, second);
                    }

                    bool switched = !JoinGeometryUtils.IsCuttingElementInJoin(doc, first, second);
                    if (switched)
                    {
                        JoinGeometryUtils.SwitchJoinOrder(doc, first, second);
                    }

                    return !joined || switched;
                default:
                    throw new ArgumentException($"'{operation}' is not an operation of this tool.");
            }
        }
    }
}
