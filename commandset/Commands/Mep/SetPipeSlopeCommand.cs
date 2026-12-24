using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Services.Mep;
using RevitMCPCommandSet.Utils;
using PointMm = RevitMCPCommandSet.Services.Mep.PointMm;

namespace RevitMCPCommandSet.Commands.Mep
{
    public sealed class SetPipeSlopeRequest
    {
        public List<long> PipeIds { get; set; }
        public double Slope { get; set; }
        public PointMm Outlet { get; set; }
    }

    /// <summary>
    /// Slopes a run that is already in the model. The outlet stays where it is; going up the run, each pipe is tilted
    /// and everything beyond it rises with its upper end, until vertical pipes, which get shorter or longer instead.
    /// The fittings are kept. If a connection doesn't survive, everything is undone.
    /// </summary>
    public class SetPipeSlopeCommand : ModelCommand<SetPipeSlopeRequest>
    {
        private const double MaxSlope = 20;
        private const double OutletTolerance = 100 / 304.8;
        private const double Tolerance = 0.5 / 304.8;
        private const double MinLength = 10 / 304.8;
        private const int MaxMoved = 3000;

        public override string CommandName => "set_pipe_slope";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public SetPipeSlopeCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        private sealed class Step
        {
            public ElementId Pipe { get; set; }
            public int LowerEnd { get; set; }
        }

        /// <summary>A vertical pipe that takes up the difference in height.</summary>
        private sealed class Riser
        {
            public Pipe Pipe { get; set; }
            public int NearEnd { get; set; }
            public ElementId PartId { get; set; }
            public int PartEnd { get; set; }
        }

        protected override object Run(UIApplication app, Document doc, SetPipeSlopeRequest request)
        {
            CheckCount(request.PipeIds, "pipeIds", 200);
            if (!(request.Slope > 0 && request.Slope <= MaxSlope))
            {
                throw new ArgumentException($"slope is in %, above 0 and up to {MaxSlope}.");
            }

            List<Pipe> pipes = request.PipeIds.Distinct().Select(id => ModelLookup.Get<Pipe>(doc, id, "a pipe")).ToList();
            foreach (Pipe pipe in pipes)
            {
                CheckPipe(pipe);
            }

            var wanted = new HashSet<long>(pipes.Select(p => p.Id.GetValue()));
            Connector outlet = FindOutlet(pipes, request.Outlet);
            XYZ outletAt = outlet.Origin;
            var before = pipes.ToDictionary(p => p.Id.GetValue(), SlopeOf);
            var order = new List<Step>();
            var moved = new HashSet<long>();
            var risers = new HashSet<long>();
            double highest = 0;

            Change(doc, "Set pipe slope", () =>
            {
                var queue = new Queue<Step>(new[] { new Step { Pipe = outlet.Owner.Id, LowerEnd = outlet.Id } });
                var done = new HashSet<long>();
                while (queue.Count > 0)
                {
                    Step step = queue.Dequeue();
                    if (!done.Add(step.Pipe.GetValue()))
                    {
                        throw new InvalidOperationException($"Pipe {step.Pipe.GetValue()} is reached by two ways, so the run is a loop and can't be sloped.");
                    }

                    order.Add(step);
                    double rise = Tilt(doc, step, request.Slope / 100, moved, risers);
                    highest = Math.Abs(rise) > Math.Abs(highest) ? rise : highest;
                    foreach (Step next in Beyond(doc, step, wanted))
                    {
                        queue.Enqueue(next);
                    }
                }

                List<long> missed = wanted.Where(id => !done.Contains(id)).ToList();
                if (missed.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"These pipes aren't connected to the run upstream of the outlet: {string.Join(", ", missed)}. Slope them in another call, with their own outlet.");
                }

                Verify(doc, order, request.Slope, outletAt);
            });

            return new
            {
                success = true,
                outlet = PointMm.From(outletAt),
                pipes = order.Select(s => new
                {
                    id = s.Pipe.GetValue(),
                    slopeBefore = Math.Round(before[s.Pipe.GetValue()], 2),
                    slope = Math.Round(SlopeOf((Pipe)doc.GetElement(s.Pipe)), 2)
                }),
                largestHeightChange = Math.Round(UnitConversion.ToMillimeters(highest), 1),
                alsoMovedIds = moved.Where(id => !wanted.Contains(id)),
                resizedVerticalPipeIds = risers
            };
        }

        private static double SlopeOf(Pipe pipe)
        {
            List<Connector> ends = PipeLinks.EndsOf(pipe).ToList();
            return PipeSlope.Of(PipeLinks.Run(ends[0].Origin, ends[1].Origin), ends[0].Origin.Z - ends[1].Origin.Z) ?? 0;
        }

        private static void CheckPipe(Pipe pipe)
        {
            long id = pipe.Id.GetValue();
            CheckMovable(pipe);
            if (!(((LocationCurve)pipe.Location).Curve is Line) || PipeLinks.EndsOf(pipe).Count() != 2)
            {
                throw new ArgumentException($"Pipe {id} isn't a straight pipe with two ends.");
            }

            if (PipeLinks.IsVertical(pipe))
            {
                throw new ArgumentException($"Pipe {id} is vertical. Leave it out: vertical pipes adjust by themselves.");
            }

            if (MepElements.ConnectorsOf(pipe).Any(c => c.ConnectorType == ConnectorType.Curve && c.IsConnected))
            {
                throw new ArgumentException($"Pipe {id} has a branch tapped into its side, without a tee, which this tool can't follow.");
            }
        }

        private static void CheckMovable(Element element)
        {
            if (element.Pinned || element.GroupId != ElementId.InvalidElementId)
            {
                throw new InvalidOperationException(
                    $"Element {element.Id.GetValue()} would have to move, but it's {(element.Pinned ? "pinned" : "in a group")}, which someone may have done on purpose. Ask the user.");
            }
        }

        private static Connector FindOutlet(List<Pipe> pipes, PointMm point)
        {
            if (point == null)
            {
                throw new ArgumentException("Give outlet, the point where the run ends downstream.");
            }

            XYZ at = point.ToFeet();
            Connector nearest = pipes.SelectMany(PipeLinks.EndsOf).OrderBy(c => c.Origin.DistanceTo(at)).First();
            return nearest.Origin.DistanceTo(at) <= OutletTolerance
                ? nearest
                : throw new ArgumentException(
                    $"No end of these pipes is at the outlet. The nearest is {PointMm.From(nearest.Origin)}, of pipe {nearest.Owner.Id.GetValue()}. Use the position get_connectors gives.");
        }

        /// <returns>How much the upper end rose, in feet.</returns>
        private static double Tilt(Document doc, Step step, double slope, HashSet<long> moved, HashSet<long> resized)
        {
            var pipe = (Pipe)doc.GetElement(step.Pipe);
            Connector low = PipeLinks.Get(doc, step.Pipe, step.LowerEnd);
            Connector high = PipeLinks.OtherEnd(low);
            XYZ lowAt = low.Origin;
            XYZ highAt = high.Origin;
            var target = new XYZ(highAt.X, highAt.Y, lowAt.Z + PipeLinks.Run(lowAt, highAt) * slope);
            double rise = target.Z - highAt.Z;
            if (Math.Abs(rise) < 1e-6)
            {
                return 0;
            }

            int highId = high.Id;
            Connector mate = PipeLinks.Mate(high);
            ElementId mateOwner = mate?.Owner.Id;
            int mateId = mate?.Id ?? 0;
            var parts = new List<ElementId>();
            var risers = new List<Riser>();
            if (mate != null)
            {
                Collect(mate.Owner, pipe, parts, risers);
                mate.DisconnectFrom(high);
            }

            foreach (Riser riser in risers)
            {
                PipeLinks.Get(doc, riser.Pipe.Id, riser.NearEnd).DisconnectFrom(PipeLinks.Get(doc, riser.PartId, riser.PartEnd));
            }

            if (parts.Count > 0)
            {
                ElementTransformUtils.MoveElements(doc, parts, XYZ.BasisZ * rise);
            }

            SetEnd(pipe, highAt, target);
            foreach (Riser riser in risers)
            {
                Connector near = PipeLinks.Get(doc, riser.Pipe.Id, riser.NearEnd);
                XYZ from = near.Origin;
                XYZ to = from + XYZ.BasisZ * rise;
                XYZ far = PipeLinks.OtherEnd(near).Origin;
                if ((from.Z - far.Z) * (to.Z - far.Z) <= 0 || Math.Abs(to.Z - far.Z) < MinLength)
                {
                    throw new InvalidOperationException(
                        $"Vertical pipe {riser.Pipe.Id.GetValue()} is too short to take up {UnitConversion.ToMillimeters(rise):0} mm.");
                }

                SetEnd(riser.Pipe, from, to);
                resized.Add(riser.Pipe.Id.GetValue());
            }

            doc.Regenerate();
            if (mateOwner != null)
            {
                PipeLinks.Get(doc, step.Pipe, highId).ConnectTo(PipeLinks.Get(doc, mateOwner, mateId));
            }

            foreach (Riser riser in risers)
            {
                PipeLinks.Get(doc, riser.Pipe.Id, riser.NearEnd).ConnectTo(PipeLinks.Get(doc, riser.PartId, riser.PartEnd));
            }

            doc.Regenerate();
            moved.UnionWith(parts.Select(p => p.GetValue()));
            return rise;
        }

        private static void SetEnd(Pipe pipe, XYZ from, XYZ to)
        {
            var location = (LocationCurve)pipe.Location;
            XYZ start = location.Curve.GetEndPoint(0);
            XYZ end = location.Curve.GetEndPoint(1);
            location.Curve = start.DistanceTo(from) < end.DistanceTo(from) ? Line.CreateBound(to, end) : Line.CreateBound(start, to);
        }

        /// <summary>Finds everything that has to rise with the end of a pipe, up to the vertical pipes.</summary>
        private static void Collect(Element first, Pipe origin, List<ElementId> parts, List<Riser> risers)
        {
            var seen = new HashSet<long> { origin.Id.GetValue() };
            var queue = new Queue<Element>();
            Enter(first);
            while (queue.Count > 0)
            {
                Element element = queue.Dequeue();
                foreach (Connector end in PipeLinks.EndsOf(element))
                {
                    Connector mate = PipeLinks.Mate(end);
                    if (mate == null)
                    {
                        continue;
                    }

                    if (mate.Owner.Id.GetValue() == origin.Id.GetValue())
                    {
                        if (element.Id.GetValue() != first.Id.GetValue())
                        {
                            throw new InvalidOperationException("The run is a loop, so it can't be sloped.");
                        }
                    }
                    else if (mate.Owner is Pipe riser && PipeLinks.IsVertical(riser))
                    {
                        CheckMovable(riser);
                        risers.Add(new Riser { Pipe = riser, NearEnd = mate.Id, PartId = element.Id, PartEnd = end.Id });
                    }
                    else
                    {
                        Enter(mate.Owner);
                    }
                }
            }

            void Enter(Element element)
            {
                if (!seen.Add(element.Id.GetValue()))
                {
                    return;
                }

                if (!(element is Pipe) && !PipeLinks.IsPart(element))
                {
                    throw new InvalidOperationException(
                        $"Element {element.Id.GetValue()} ('{element.Name}', {element.Category?.Name}) would have to move, because no vertical pipe between it and the run can take up the difference. Ask the user.");
                }

                if (element is Pipe pipe && MepElements.ConnectorsOf(pipe).Any(c => c.ConnectorType == ConnectorType.Curve && c.IsConnected))
                {
                    throw new InvalidOperationException($"Pipe {element.Id.GetValue()} has a branch tapped into its side, which this tool can't follow.");
                }

                CheckMovable(element);
                if (seen.Count > MaxMoved)
                {
                    throw new InvalidOperationException($"More than {MaxMoved} elements would have to move. Check that outlet is the downstream end.");
                }

                parts.Add(element.Id);
                queue.Enqueue(element);
            }
        }

        /// <summary>The next pipes of the run, going upstream.</summary>
        private static List<Step> Beyond(Document doc, Step step, HashSet<long> wanted)
        {
            var next = new List<Step>();
            Connector high = PipeLinks.OtherEnd(PipeLinks.Get(doc, step.Pipe, step.LowerEnd));
            var seen = new HashSet<long> { step.Pipe.GetValue() };
            var queue = new Queue<Connector>();
            Enqueue(PipeLinks.Mate(high));
            while (queue.Count > 0)
            {
                Connector entry = queue.Dequeue();
                if (!seen.Add(entry.Owner.Id.GetValue()))
                {
                    continue;
                }

                if (wanted.Contains(entry.Owner.Id.GetValue()))
                {
                    next.Add(new Step { Pipe = entry.Owner.Id, LowerEnd = entry.Id });
                    continue;
                }

                // Past a vertical pipe or a fixture is another run.
                if (entry.Owner is Pipe pipe ? !PipeLinks.IsVertical(pipe) : PipeLinks.IsPart(entry.Owner))
                {
                    foreach (Connector end in PipeLinks.EndsOf(entry.Owner).Where(c => c.Id != entry.Id))
                    {
                        Enqueue(PipeLinks.Mate(end));
                    }
                }
            }

            return next;

            void Enqueue(Connector connector)
            {
                if (connector != null)
                {
                    queue.Enqueue(connector);
                }
            }
        }

        /// <summary>Revit may bend, move or disconnect things to make them fit, so look at what it kept.</summary>
        private static void Verify(Document doc, List<Step> order, double slope, XYZ outletAt)
        {
            Connector outlet = PipeLinks.Get(doc, order[0].Pipe, order[0].LowerEnd);
            if (outlet.Origin.DistanceTo(outletAt) > Tolerance)
            {
                throw new InvalidOperationException("Revit moved the outlet to make the connections fit, so nothing was changed.");
            }

            foreach (Step step in order)
            {
                var pipe = (Pipe)doc.GetElement(step.Pipe);
                Connector low = PipeLinks.Get(doc, step.Pipe, step.LowerEnd);
                Connector high = PipeLinks.OtherEnd(low);
                if (Math.Abs(SlopeOf(pipe) - slope) > 0.02 || high.Origin.Z <= low.Origin.Z)
                {
                    throw new InvalidOperationException($"Revit left pipe {pipe.Id.GetValue()} with a slope of {SlopeOf(pipe):0.##}%, so nothing was changed.");
                }

                foreach (Connector end in new[] { low, high })
                {
                    Connector mate = PipeLinks.Mate(end);
                    if (mate != null && mate.Origin.DistanceTo(end.Origin) > Tolerance)
                    {
                        throw new InvalidOperationException(
                            $"Pipe {pipe.Id.GetValue()} no longer meets element {mate.Owner.Id.GetValue()}, so nothing was changed.");
                    }
                }
            }
        }
    }
}
