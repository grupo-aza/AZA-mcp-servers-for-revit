using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    public sealed class CreateStairsRequest
    {
        public List<NewStair> Stairs { get; set; }
        public StairLimits Limits { get; set; }
    }

    public sealed class NewStair
    {
        public string BottomLevel { get; set; }
        public string TopLevel { get; set; }
        public double BottomOffset { get; set; }
        public double TopOffset { get; set; }
        public long? TypeId { get; set; }

        /// <summary>straight, landing, l or u.</summary>
        public string Shape { get; set; } = "straight";

        /// <summary>The middle of the first riser.</summary>
        public PointMm Start { get; set; }

        /// <summary>Where the first run climbs to, in degrees counterclockwise from +X.</summary>
        public double Direction { get; set; }

        public double Width { get; set; } = 1200;
        public int? Risers { get; set; }
        public double? Tread { get; set; }

        /// <summary>Risers before the landing. Half of them if not given.</summary>
        public int? FirstRunRisers { get; set; }

        public double? LandingLength { get; set; }
        public double Gap { get; set; } = 100;
        public string Turn { get; set; } = "left";
        public bool Railings { get; set; } = true;
    }

    public class CreateStairsCommand : ModelCommand<CreateStairsRequest>
    {
        public override string CommandName => "create_stairs";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateStairsCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateStairsRequest request)
        {
            CheckCount(request.Stairs, "stairs", 20);
            var limits = request.Limits ?? new StairLimits();
            List<ElementId> ids = ForEach(request.Stairs, "Stair", s => Create(doc, s, limits));
            return new
            {
                success = true,
                limits,
                stairs = ids.Select(id => StairReport.Describe((Stairs)doc.GetElement(id), limits)).ToList()
            };
        }

        private static ElementId Create(Document doc, NewStair request, StairLimits limits)
        {
            Level bottom = ModelLookup.FindLevel(doc, request.BottomLevel ?? throw new ArgumentException("A stair needs bottomLevel."));
            Level top = ModelLookup.FindLevel(doc, request.TopLevel ?? throw new ArgumentException("A stair needs topLevel."));
            double height = UnitConversion.ToMillimeters(top.Elevation - bottom.Elevation) + request.TopOffset - request.BottomOffset;
            if (top.Elevation <= bottom.Elevation || height < 200)
            {
                throw new ArgumentException($"'{top.Name}' must be above '{bottom.Name}'.");
            }

            if (request.Start == null || request.Width < 300)
            {
                throw new ArgumentException("A stair needs start, and a width of at least 300 mm.");
            }

            StairsType type = request.TypeId.HasValue ? ModelLookup.Get<StairsType>(doc, request.TypeId.Value, "a stair type") : null;
            int risers = request.Risers ?? limits.RisersFor(height);
            double tread = request.Tread ?? limits.TreadFor(height / risers);
            List<StairLayout.Run> layout = StairLayout.Create(
                (request.Shape ?? "straight").ToLowerInvariant(), risers, request.FirstRunRisers ?? (risers + 1) / 2, tread, request.Width,
                request.LandingLength ?? request.Width, request.Gap, request.Turn != "right");

            using (var scope = new StairsEditScope(doc, "Create stairs"))
            {
                ElementId id = scope.Start(bottom.Id, top.Id);
                var stairs = (Stairs)doc.GetElement(id);
                Change(doc, "Set up stairs", () =>
                {
                    if (type != null)
                    {
                        stairs.ChangeTypeId(type.Id);
                    }

                    stairs.get_Parameter(BuiltInParameter.STAIRS_BASE_OFFSET).Set(request.BottomOffset / 304.8);
                    stairs.get_Parameter(BuiltInParameter.STAIRS_TOP_OFFSET).Set(request.TopOffset / 304.8);
                    CheckType((StairsType)doc.GetElement(stairs.GetTypeId()), height / risers, tread, request.Width);
                    stairs.DesiredRisersNumber = risers;
                    stairs.ActualTreadDepth = tread / 304.8;
                });
                Change(doc, "Create runs", () => AddRuns(doc, stairs, request, layout));
                scope.Commit(new LeaveToGuard());

                Change(doc, "Stair railings", () =>
                {
                    if (!request.Railings)
                    {
                        doc.Delete(((Stairs)doc.GetElement(id)).GetAssociatedRailings());
                    }
                });
                return id;
            }
        }

        /// <summary>Revit makes the stair anyway, with a warning that nobody sees in a chat.</summary>
        private static void CheckType(StairsType type, double riser, double tread, double width)
        {
            double maxRiser = UnitConversion.ToMillimeters(type.MaxRiserHeight);
            double minTread = UnitConversion.ToMillimeters(type.MinTreadDepth);
            double minWidth = UnitConversion.ToMillimeters(type.MinRunWidth);
            if (riser > maxRiser + 0.05 || tread < minTread - 0.05 || width < minWidth - 0.05)
            {
                throw new ArgumentException(
                    $"The stair type '{type.Name}' ({type.Id.GetValue()}) takes risers up to {maxRiser:0.#}, treads from {minTread:0.#} and widths from {minWidth:0.#} mm, "
                    + $"and this stair would have {riser:0.#}, {tread:0.#} and {width:0.#}. Choose another typeId, or other measures.");
            }
        }

        private static void AddRuns(Document doc, Stairs stairs, NewStair request, List<StairLayout.Run> layout)
        {
            double angle = request.Direction * Math.PI / 180, cos = Math.Cos(angle), sin = Math.Sin(angle);
            StairsRun previous = null;
            foreach (StairLayout.Run part in layout)
            {
                double z = previous?.TopElevation ?? stairs.BaseElevation;
                XYZ At(double x, double y) => new XYZ(
                    (request.Start.X + x * cos - y * sin) / 304.8, (request.Start.Y + x * sin + y * cos) / 304.8, z);
                StairsRun run = StairsRun.CreateStraightRun(
                    doc, stairs.Id, Line.CreateBound(At(part.X1, part.Y1), At(part.X2, part.Y2)), StairsRunJustification.Center);
                run.ActualRunWidth = request.Width / 304.8;
                doc.Regenerate();
                if (run.ActualRisersNumber != part.Risers)
                {
                    throw new InvalidOperationException($"Revit made a run with {run.ActualRisersNumber} risers instead of {part.Risers}.");
                }

                if (previous != null)
                {
                    StairsLanding.CreateAutomaticLanding(doc, previous.Id, run.Id);
                }

                previous = run;
            }
        }

        /// <summary><see cref="CommandGuard"/> looks at the failures of every transaction, so nothing to do here.</summary>
        private sealed class LeaveToGuard : IFailuresPreprocessor
        {
            public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor) => FailureProcessingResult.Continue;
        }
    }
}
