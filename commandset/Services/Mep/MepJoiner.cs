using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Newtonsoft.Json;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Services.Mep
{
    public sealed class PointMm
    {
        [JsonProperty("x")]
        public double X { get; set; }

        [JsonProperty("y")]
        public double Y { get; set; }

        [JsonProperty("z")]
        public double Z { get; set; }

        public XYZ ToFeet() => new XYZ(X / 304.8, Y / 304.8, Z / 304.8);

        public static PointMm From(XYZ point) => new PointMm
        {
            X = Math.Round(UnitConversion.ToMillimeters(point.X), 2),
            Y = Math.Round(UnitConversion.ToMillimeters(point.Y), 2),
            Z = Math.Round(UnitConversion.ToMillimeters(point.Z), 2)
        };

        public override string ToString() => FormattableString.Invariant($"({X}, {Y}, {Z}) mm");
    }

    public sealed class JunctionResult
    {
        [JsonProperty("point")]
        public PointMm Point { get; set; }

        [JsonProperty("fitting")]
        public string Fitting { get; set; }

        /// <summary>The fixture or equipment joined here, if any.</summary>
        [JsonProperty("deviceId", NullValueHandling = NullValueHandling.Ignore)]
        public long? DeviceId { get; set; }

        [JsonProperty("fittingId", NullValueHandling = NullValueHandling.Ignore)]
        public long? FittingId { get; set; }

        [JsonProperty("fittingType", NullValueHandling = NullValueHandling.Ignore)]
        public string FittingType { get; set; }

        /// <summary>True only after checking in the committed model that no end was left open here.</summary>
        [JsonProperty("connected")]
        public bool Connected { get; set; }

        [JsonProperty("splitPipes", NullValueHandling = NullValueHandling.Ignore)]
        public List<object> SplitPipes { get; set; }

        [JsonProperty("error", NullValueHandling = NullValueHandling.Ignore)]
        public string Error { get; set; }
    }

    /// <summary>
    /// Adds the fittings where the open ends of pipes or conduits meet, or where one ends on the middle of a pipe,
    /// and connects the ends that are at a connector of a fixture or equipment.
    /// Each junction has its own transaction, so one that fails leaves the others alone.
    /// </summary>
    internal sealed class MepJoiner
    {
        /// <summary>Ends this close are the same point.</summary>
        private const double Tolerance = 1 / 304.8;

        private readonly Document _doc;
        private readonly List<ElementId> _curves;
        private readonly List<ElementId> _devices;

        /// <param name="devices">Fixtures, equipment or other families with connectors the curves may reach.</param>
        public MepJoiner(Document doc, IEnumerable<ElementId> curves, IEnumerable<ElementId> devices)
        {
            _doc = doc;
            _curves = curves.Distinct(new IdComparer()).ToList();
            _devices = devices.ToList();
        }

        public List<JunctionResult> Junctions { get; } = new List<JunctionResult>();

        public List<string> Warnings { get; } = new List<string>();

        /// <summary>The pipes and conduits taking part, including pieces made by splitting pipes.</summary>
        public IEnumerable<ElementId> Curves => _curves;

        /// <summary>Points where an end stays open because nothing else reaches it.</summary>
        public List<PointMm> OpenEnds { get; } = new List<PointMm>();

        public void Join()
        {
            var points = new List<XYZ>();
            foreach (Connector end in _curves.Select(Curve).SelectMany(OpenEndsOf))
            {
                if (!points.Any(p => p.DistanceTo(end.Origin) <= Tolerance))
                {
                    points.Add(end.Origin);
                }
            }

            foreach (XYZ point in points)
            {
                JoinAt(point);
            }
        }

        private void JoinAt(XYZ point)
        {
            List<Connector> ends = EndsAt(point);
            List<MEPCurve> through = _curves.Select(Curve).Where(c => PassesThrough(c, point)).ToList();
            List<Connector> devices = DeviceConnectorsAt(point, ends);
            if (ends.Count + through.Count + devices.Count < 2)
            {
                OpenEnds.Add(PointMm.From(point));
                return;
            }

            var result = new JunctionResult { Point = PointMm.From(point) };
            Junctions.Add(result);
            var pieces = new List<ElementId>();
            var failures = new FailureCollector();
            try
            {
                FamilyInstance fitting;
                using (Transaction transaction = failures.Start(_doc, "AZAMCP: join pipes"))
                {
                    if (devices.Count > 0)
                    {
                        result.DeviceId = devices[0].Owner.Id.GetValue();
                        if (ends.Count != 1 || through.Count > 0 || devices.Count > 1)
                        {
                            throw new InvalidOperationException(
                                "Only one segment can reach a connector of a fixture or equipment. Draw one segment out of it and branch further along.");
                        }
                    }

                    foreach (MEPCurve curve in through)
                    {
                        if (!(curve is Pipe))
                        {
                            throw new InvalidOperationException(
                                $"A conduit ends on the middle of conduit {curve.Id.GetValue()}. Revit can only split pipes, so draw that conduit as two segments that meet here.");
                        }

                        ElementId piece = PlumbingUtils.BreakCurve(_doc, curve.Id, OnCurve(curve, point));
                        if (piece == null || piece == ElementId.InvalidElementId)
                        {
                            throw new InvalidOperationException($"Revit couldn't split pipe {curve.Id.GetValue()} here.");
                        }

                        pieces.Add(piece);
                        (result.SplitPipes = result.SplitPipes ?? new List<object>())
                            .Add(new { pipeId = curve.Id.GetValue(), newPieceId = piece.GetValue() });
                    }

                    if (pieces.Count > 0)
                    {
                        _doc.Regenerate();
                        ends = EndsAt(point, pieces);
                    }

                    if (devices.Count > 0)
                    {
                        fitting = JoinToDevice(ends[0], devices[0], result);
                    }
                    else
                    {
                        PipeJunction.Plan plan = PipeJunction.Choose(ends.Select(Describe).ToList());
                        result.Fitting = plan.Kind.ToString().ToLowerInvariant();
                        fitting = Create(plan.Kind, plan.Order.Select(i => ends[i]).ToList());
                    }

                    if (transaction.Commit() != TransactionStatus.Committed)
                    {
                        throw new InvalidOperationException(failures.Errors.Count > 0
                            ? string.Join(" ", failures.Errors)
                            : "Revit rolled the fitting back without giving a reason.");
                    }
                }

                _curves.AddRange(pieces);
                Warnings.AddRange(failures.Warnings.Except(Warnings));
                result.Connected = EndsAt(point).Count == 0 && DeviceConnectorsAt(point, null).Count == 0;
                if (fitting != null && fitting.IsValidObject)
                {
                    result.FittingId = fitting.Id.GetValue();
                    result.FittingType = $"{fitting.Symbol.FamilyName}: {fitting.Symbol.Name}";
                    result.Connected &= fitting.MEPModel.ConnectorManager.Connectors
                        .Cast<Connector>()
                        .Count(c => c.IsConnected) >= ends.Count + devices.Count;
                }

                if (!result.Connected)
                {
                    result.Error = "Revit placed the fitting but left an end unconnected here.";
                }
            }
            catch (Exception ex)
            {
                // The transaction was rolled back, and with it any split.
                result.SplitPipes = null;
                result.Error = Explain(result.Fitting, ex);
            }
        }

        /// <returns>The transition, or null when the pipe connects directly.</returns>
        private FamilyInstance JoinToDevice(Connector end, Connector device, JunctionResult result)
        {
            // Read before connecting: Revit may move the device or give the pipe the device's system to make them fit.
            Element curve = end.Owner;
            var instance = (FamilyInstance)device.Owner;
            Transform placed = instance.GetTransform();
            ElementId system = SystemOf(curve);

            FamilyInstance fitting = null;
            if (PipeJunction.NeedsTransition(Describe(end), Describe(device)))
            {
                result.Fitting = "transition";
                fitting = _doc.Create.NewTransitionFitting(end, device);
            }
            else
            {
                result.Fitting = "direct connection";
                end.ConnectTo(device);
            }

            _doc.Regenerate();
            if (!instance.GetTransform().AlmostEqual(placed))
            {
                throw new InvalidOperationException(
                    $"Connecting would make Revit move element {instance.Id.GetValue()}, so it was left unconnected.");
            }

            if (SystemOf(curve).GetValue() != system.GetValue())
            {
                throw new InvalidOperationException(
                    $"This connector would change the pipe's system from '{_doc.GetElement(system)?.Name}' to '{_doc.GetElement(SystemOf(curve))?.Name}', so it was left unconnected. Use a pipe of the connector's system.");
            }

            return fitting;
        }

        private static ElementId SystemOf(Element curve) =>
            curve.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;

        private FamilyInstance Create(FittingKind kind, List<Connector> ends)
        {
            Autodesk.Revit.Creation.Document create = _doc.Create;
            switch (kind)
            {
                case FittingKind.Elbow: return create.NewElbowFitting(ends[0], ends[1]);
                case FittingKind.Union: return create.NewUnionFitting(ends[0], ends[1]);
                case FittingKind.Transition: return create.NewTransitionFitting(ends[0], ends[1]);
                case FittingKind.Tee: return create.NewTeeFitting(ends[0], ends[1], ends[2]);
                case FittingKind.Cross: return create.NewCrossFitting(ends[0], ends[1], ends[2], ends[3]);
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private static string Explain(string fitting, Exception ex) =>
            fitting == null || ex is InvalidOperationException && !(ex is Autodesk.Revit.Exceptions.InvalidOperationException)
                ? ex.Message
                : $"Revit couldn't place the {fitting}: {ex.Message} Usual causes: the type has no {fitting} in its routing preferences or fittings, the family has no such size or angle, the segments are too short for it, or a fixture's connector is for another system.";

        private MEPCurve Curve(ElementId id) => (MEPCurve)_doc.GetElement(id);

        private List<Connector> EndsAt(XYZ point, IEnumerable<ElementId> extra = null) =>
            _curves.Concat(extra ?? Enumerable.Empty<ElementId>())
                .Select(Curve)
                .SelectMany(OpenEndsOf)
                .Where(c => c.Origin.DistanceTo(point) <= Tolerance)
                .ToList();

        /// <param name="ends">Only connectors these can join count; null for any.</param>
        private List<Connector> DeviceConnectorsAt(XYZ point, List<Connector> ends) =>
            _devices
                .SelectMany(id => OpenConnectorsOf(_doc.GetElement(id)))
                .Where(c => c.Origin.DistanceTo(point) <= Tolerance && (ends == null || ends.Any(e => e.Domain == c.Domain)))
                .ToList();

        /// <summary>The free connectors of a fixture or equipment that a pipe or conduit can join.</summary>
        public static IEnumerable<Connector> OpenConnectorsOf(Element device) =>
            MepElements.ConnectorsOf(device).Where(c =>
                c.ConnectorType == ConnectorType.End
                && (c.Domain == Domain.DomainPiping || c.Domain == Domain.DomainCableTrayConduit)
                && c.Shape == ConnectorProfileType.Round
                && !c.IsConnected);

        public static IEnumerable<Connector> OpenEndsOf(MEPCurve curve) =>
            curve.ConnectorManager.Connectors
                .Cast<Connector>()
                .Where(c => c.ConnectorType == ConnectorType.End && !c.IsConnected);

        private static bool PassesThrough(MEPCurve curve, XYZ point)
        {
            Curve line = (curve.Location as LocationCurve)?.Curve;
            return line != null
                && line.Distance(point) <= Tolerance
                && line.GetEndPoint(0).DistanceTo(point) > Tolerance
                && line.GetEndPoint(1).DistanceTo(point) > Tolerance;
        }

        private static XYZ OnCurve(MEPCurve curve, XYZ point) =>
            ((LocationCurve)curve.Location).Curve.Project(point).XYZPoint;

        private static PipeJunction.End Describe(Connector connector)
        {
            XYZ outward = connector.CoordinateSystem.BasisZ;
            return new PipeJunction.End { X = outward.X, Y = outward.Y, Z = outward.Z, Diameter = connector.Radius * 2 };
        }

        private sealed class IdComparer : IEqualityComparer<ElementId>
        {
            public bool Equals(ElementId a, ElementId b) => a.GetValue() == b.GetValue();
            public int GetHashCode(ElementId id) => id.GetValue().GetHashCode();
        }
    }
}
