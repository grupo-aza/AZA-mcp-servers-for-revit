using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using RevitMCPCommandSet.Services.Mep;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Mep
{
    /// <summary>
    /// Follows a drainage network upstream from where it empties. Each pipe has to rise from the point it is reached at,
    /// or else its water runs away from the outlet.
    /// </summary>
    internal sealed class FlowDirection
    {
        public sealed class Uphill
        {
            public MEPCurve Pipe { get; set; }

            /// <summary>The end toward the outlet, which should be the lower one.</summary>
            public XYZ TowardOutlet { get; set; }

            public XYZ Other { get; set; }
        }

        public List<Uphill> Against { get; } = new List<Uphill>();

        /// <summary>Pipes with no way to any of the outlets.</summary>
        public List<MEPCurve> Unreached { get; }

        /// <param name="tolerance">Rises up to this, in feet, count as level.</param>
        public FlowDirection(IReadOnlyDictionary<long, Element> network, IEnumerable<Element> outlets, double tolerance)
        {
            var reached = new HashSet<long>();
            var queue = new Queue<(Element Element, Connector Entry)>();
            foreach (Element outlet in outlets)
            {
                queue.Enqueue((outlet, outlet is MEPCurve pipe ? OpenEnd(pipe) : null));
            }

            // Breadth first, so in a loop each pipe is reached by its shortest way to an outlet.
            while (queue.Count > 0)
            {
                (Element element, Connector entry) = queue.Dequeue();
                if (!reached.Add(element.Id.GetValue()))
                {
                    continue;
                }

                List<Connector> connectors = MepElements.ConnectorsOf(element).Where(c => c.Domain == Domain.DomainPiping).ToList();
                if (element is MEPCurve curve)
                {
                    Connector lowest = connectors
                        .Where(c => c.ConnectorType == ConnectorType.End && c.Id != entry.Id)
                        .OrderBy(c => c.Origin.Z)
                        .FirstOrDefault();
                    if (lowest != null && lowest.Origin.Z < entry.Origin.Z - tolerance)
                    {
                        Against.Add(new Uphill { Pipe = curve, TowardOutlet = entry.Origin, Other = lowest.Origin });
                    }
                }

                // Boxes are passed through, but only into pipes of this network: a fixture has cold water too.
                foreach (Connector mate in connectors.SelectMany(PipeLinks.MatesOf))
                {
                    if (!(mate.Owner is MEPCurve) || network.ContainsKey(mate.Owner.Id.GetValue()))
                    {
                        queue.Enqueue((mate.Owner, mate));
                    }
                }
            }

            Unreached = network.Values.OfType<MEPCurve>().Where(p => !reached.Contains(p.Id.GetValue())).ToList();
        }

        private static Connector OpenEnd(MEPCurve pipe)
        {
            List<Connector> open = PipeLinks.EndsOf(pipe).Where(c => !c.IsConnected).ToList();
            return open.Count == 1
                ? open[0]
                : throw new ArgumentException(
                    $"Pipe {pipe.Id.GetValue()} has {open.Count} open ends, so it isn't clear where it empties. As an outlet, give a pipe with one open end, or the box or fitting at the end of the network.");
        }
    }
}
