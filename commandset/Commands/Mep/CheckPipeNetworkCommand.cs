using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Services.Mep;
using RevitMCPCommandSet.Utils;
using PointMm = RevitMCPCommandSet.Services.Mep.PointMm;

namespace RevitMCPCommandSet.Commands.Mep
{
    public sealed class CheckPipeNetworkRequest
    {
        public List<string> SystemTypes { get; set; }
        public List<long> ElementIds { get; set; }
        public List<PipeSlope.Minimum> MinSlopes { get; set; }

        /// <summary>Where the network empties. Without any, the direction of the flow isn't checked.</summary>
        public List<long> OutletIds { get; set; }
    }

    /// <summary>Looks for what stops a drainage network from working. Changes nothing.</summary>
    public class CheckPipeNetworkCommand : ModelCommand<CheckPipeNetworkRequest>
    {
        private const int MaxListed = 100;
        private const int MaxElements = 50000;
        private const double Flat = 0.5 / 304.8;

        public override string CommandName => "check_pipe_network";

        public CheckPipeNetworkCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CheckPipeNetworkRequest request)
        {
            CheckCount(request.MinSlopes, "minSlopes", 20);
            Dictionary<long, Element> network = Network(doc, request);
            List<Pipe> pipes = network.Values.OfType<Pipe>().ToList();
            if (pipes.Count == 0)
            {
                throw new InvalidOperationException("There are no pipes there.");
            }

            var tooFlat = new List<object>();
            int horizontal = 0;
            foreach (Pipe pipe in pipes)
            {
                List<Connector> ends = PipeLinks.EndsOf(pipe).OrderByDescending(c => c.Origin.Z).ToList();
                if (ends.Count != 2 || PipeLinks.IsVertical(pipe))
                {
                    continue;
                }

                horizontal++;
                double run = PipeLinks.Run(ends[0].Origin, ends[1].Origin);
                double slope = PipeSlope.Of(run, ends[0].Origin.Z - ends[1].Origin.Z) ?? 0;
                double diameter = UnitConversion.ToMillimeters(pipe.Diameter);
                double minimum = PipeSlope.MinimumFor(request.MinSlopes, diameter);
                if (PipeSlope.IsBelow(slope, minimum))
                {
                    tooFlat.Add(new
                    {
                        pipeId = pipe.Id.GetValue(),
                        system = PipeLinks.SystemName(pipe),
                        diameter = Math.Round(diameter, 1),
                        slope = Math.Round(slope, 2),
                        minimum,
                        length = Math.Round(UnitConversion.ToMillimeters(run)),
                        high = PointMm.From(ends[0].Origin),
                        low = PointMm.From(ends[1].Origin)
                    });
                }
            }

            // An outlet's open end is where the water should leave.
            List<object> openEnds = network.Values
                .Where(e => (e is Pipe || PipeLinks.IsPart(e)) && request.OutletIds?.Contains(e.Id.GetValue()) != true)
                .SelectMany(e => PipeLinks.EndsOf(e).Where(c => !c.IsConnected))
                .Select(c => (object)new { elementId = c.Owner.Id.GetValue(), category = c.Owner.Category?.Name, point = PointMm.From(c.Origin) })
                .ToList();
            List<object> lowPoints = LowPoints(network);
            FlowDirection flow = request.OutletIds?.Count > 0
                ? new FlowDirection(network, ModelLookup.Elements(doc, request.OutletIds).Select(doc.GetElement), Flat)
                : null;
            return new
            {
                ok = tooFlat.Count + openEnds.Count + lowPoints.Count + (flow?.Against.Count + flow?.Unreached.Count ?? 0) == 0,
                pipes = pipes.Count,
                horizontalPipes = horizontal,
                belowMinimum = new { count = tooFlat.Count, pipes = tooFlat.Take(MaxListed) },
                lowPoints = new { count = lowPoints.Count, points = lowPoints.Take(MaxListed) },
                openEnds = new { count = openEnds.Count, ends = openEnds.Take(MaxListed) },
                flow = Describe(flow)
            };
        }

        private static object Describe(FlowDirection flow) => flow == null
            ? (object)"Not checked: give outletIds, where the network empties."
            : new
            {
                againstFlow = new
                {
                    count = flow.Against.Count,
                    pipes = flow.Against.Take(MaxListed).Select(u => new
                    {
                        pipeId = u.Pipe.Id.GetValue(),
                        system = u.Pipe.MEPSystem?.Name,
                        towardOutlet = PointMm.From(u.TowardOutlet),
                        otherEnd = PointMm.From(u.Other),
                        fall = Math.Round(UnitConversion.ToMillimeters(u.TowardOutlet.Z - u.Other.Z), 1)
                    })
                },
                notConnectedToOutlet = new { count = flow.Unreached.Count, pipeIds = flow.Unreached.Take(MaxListed).Select(p => p.Id.GetValue()) }
            };

        private static Dictionary<long, Element> Network(Document doc, CheckPipeNetworkRequest request)
        {
            var found = new Dictionary<long, Element>();
            if (request.ElementIds?.Count > 0)
            {
                var queue = new Queue<Element>(ModelLookup.Elements(doc, request.ElementIds).Select(doc.GetElement));
                while (queue.Count > 0 && found.Count < MaxElements)
                {
                    Element element = queue.Dequeue();
                    if (found.ContainsKey(element.Id.GetValue()))
                    {
                        continue;
                    }

                    found[element.Id.GetValue()] = element;

                    // Fixtures and equipment end the search: beyond them is another network, such as cold water.
                    if (element is MEPCurve || PipeLinks.IsPart(element) || found.Count <= request.ElementIds.Count)
                    {
                        foreach (Connector mate in MepElements.ConnectorsOf(element).Where(c => c.Domain == Domain.DomainPiping).SelectMany(PipeLinks.MatesOf))
                        {
                            queue.Enqueue(mate.Owner);
                        }
                    }
                }

                return found;
            }

            CheckCount(request.SystemTypes, "systemTypes", 20);
            foreach (Pipe pipe in PipeLinks.PipesOf(doc, PipeLinks.SystemTypes(doc, request.SystemTypes)))
            {
                found[pipe.Id.GetValue()] = pipe;
                foreach (Element part in PipeLinks.EndsOf(pipe).SelectMany(PipeLinks.MatesOf).Select(c => c.Owner).Where(PipeLinks.IsPart))
                {
                    found[part.Id.GetValue()] = part;
                }
            }

            return found;
        }

        /// <summary>Joints that every pipe comes down to and none leaves.</summary>
        private static List<object> LowPoints(Dictionary<long, Element> network)
        {
            var results = new List<object>();
            var seen = new HashSet<long>();
            foreach (Element first in network.Values.Where(PipeLinks.IsPart))
            {
                // Fittings joined straight to each other work as one joint.
                var parts = new List<Element>();
                var queue = new Queue<Element>(new[] { first });
                var rises = new List<double>();
                bool isWhole = true;
                while (queue.Count > 0)
                {
                    Element part = queue.Dequeue();
                    if (!seen.Add(part.Id.GetValue()))
                    {
                        continue;
                    }

                    parts.Add(part);
                    foreach (Connector end in PipeLinks.EndsOf(part))
                    {
                        Connector mate = PipeLinks.Mate(end);
                        if (mate != null && PipeLinks.IsPart(mate.Owner))
                        {
                            queue.Enqueue(mate.Owner);
                        }
                        else if (mate?.Owner is Pipe && mate.ConnectorType == ConnectorType.End)
                        {
                            rises.Add(PipeLinks.OtherEnd(mate).Origin.Z - mate.Origin.Z);
                        }
                        else
                        {
                            // An open end, a fixture or a box: water may leave through it.
                            isWhole = false;
                        }
                    }
                }

                if (isWhole && parts.Count > 0 && PipeSlope.TrapsWater(rises, Flat))
                {
                    results.Add(new
                    {
                        elementIds = parts.Select(p => p.Id.GetValue()),
                        point = PointMm.From(PipeLinks.EndsOf(parts[0]).First().Origin),
                        problem = "Every pipe here comes down to this point and none leaves it, so water stays."
                    });
                }
            }

            return results;
        }
    }
}
