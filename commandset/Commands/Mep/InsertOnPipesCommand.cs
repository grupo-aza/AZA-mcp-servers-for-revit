using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Services.Mep;
using RevitMCPCommandSet.Utils;
using PointMm = RevitMCPCommandSet.Services.Mep.PointMm;

namespace RevitMCPCommandSet.Commands.Mep
{
    public sealed class InsertOnPipesRequest
    {
        public List<PipeInsert> Items { get; set; }
    }

    public sealed class PipeInsert
    {
        public long PipeId { get; set; }
        public long TypeId { get; set; }
        public PointMm Point { get; set; }

        /// <summary>Degrees around the pipe.</summary>
        public double Rotation { get; set; }
    }

    /// <summary>Puts valves and other accessories in the middle of pipes: splits the pipe and connects both sides.</summary>
    public class InsertOnPipesCommand : ModelCommand<InsertOnPipesRequest>
    {
        private const double Tolerance = 0.5 / 304.8;
        private const double PointTolerance = 50 / 304.8;
        private const double MinLength = 5 / 304.8;

        public override string CommandName => "insert_on_pipes";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public InsertOnPipesCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, InsertOnPipesRequest request)
        {
            CheckCount(request.Items, "items", 100);
            List<object> results = null;
            Change(doc, "Insert on pipes", () => results = ForEach(request.Items, "Item", item => Insert(doc, item)));
            return new { success = true, items = results };
        }

        private static object Insert(Document doc, PipeInsert item)
        {
            Pipe pipe = ModelLookup.Get<Pipe>(doc, item.PipeId, "a pipe");
            FamilySymbol symbol = ModelLookup.Get<FamilySymbol>(doc, item.TypeId, "a family type");
            if (item.Point == null)
            {
                throw new ArgumentException("Give the point on the pipe.");
            }

            // An earlier item may have split this pipe, so the point can be on the other piece.
            XYZ wanted = item.Point.ToFeet();
            pipe = PieceAt(doc, pipe, wanted);
            var line = (Line)((LocationCurve)pipe.Location).Curve;
            XYZ point = line.Project(wanted).XYZPoint;
            XYZ direction = line.Direction;
            if (!symbol.IsActive)
            {
                symbol.Activate();
                doc.Regenerate();
            }

            FamilyInstance part = doc.Create.NewFamilyInstance(point, symbol, pipe.ReferenceLevel, StructuralType.NonStructural);
            doc.Regenerate();
            (int back, int front) = StraightEnds(part);
            Size(doc, part, back, pipe.Diameter);
            Size(doc, part, front, pipe.Diameter);
            doc.Regenerate();
            Align(doc, part, front, point, direction, item.Rotation);

            XYZ middle = (End(doc, part, back).Origin + End(doc, part, front).Origin) / 2;
            ElementTransformUtils.MoveElement(doc, part.Id, point - middle);
            doc.Regenerate();

            XYZ backAt = End(doc, part, back).Origin;
            XYZ frontAt = End(doc, part, front).Origin;
            double half = (frontAt - point).DotProduct(direction);
            if (half <= 0 || line.Distance(backAt) > Tolerance || line.Distance(frontAt) > Tolerance)
            {
                throw new InvalidOperationException($"'{symbol.FamilyName}' can't be lined up with pipe {pipe.Id.GetValue()}.");
            }

            if (point.DistanceTo(line.GetEndPoint(0)) < half + MinLength || point.DistanceTo(line.GetEndPoint(1)) < half + MinLength)
            {
                throw new InvalidOperationException(
                    $"'{symbol.FamilyName}' takes {UnitConversion.ToMillimeters(half * 2):0} mm and doesn't fit there on pipe {pipe.Id.GetValue()}.");
            }

            ElementId otherId = PlumbingUtils.BreakCurve(doc, pipe.Id, point);
            doc.Regenerate();

            // Revit may keep the original id on either side.
            var other = (Pipe)doc.GetElement(otherId);
            bool isOriginalBack = IsBehind(pipe, point, direction);
            Join(doc, isOriginalBack ? pipe : other, part, back, point);
            Join(doc, isOriginalBack ? other : pipe, part, front, point);
            doc.Regenerate();
            foreach (int id in new[] { back, front })
            {
                Connector end = End(doc, part, id);
                Connector mate = PipeLinks.Mate(end);
                if (!(mate?.Owner is Pipe) || mate.Origin.DistanceTo(end.Origin) > Tolerance)
                {
                    throw new InvalidOperationException($"Revit didn't keep '{symbol.FamilyName}' connected to pipe {pipe.Id.GetValue()}.");
                }
            }

            return new
            {
                id = part.Id.GetValue(),
                type = $"{symbol.FamilyName}: {symbol.Name}",
                point = PointMm.From(point),
                pipeIds = new[] { pipe.Id.GetValue(), otherId.GetValue() }
            };
        }

        private static Pipe PieceAt(Document doc, Pipe pipe, XYZ point)
        {
            if (IsOn(pipe, point))
            {
                return pipe;
            }

            // Pieces of the same pipe are joined by what was inserted between them.
            var seen = new HashSet<long> { pipe.Id.GetValue() };
            var queue = new Queue<Element>(new Element[] { pipe });
            while (queue.Count > 0 && seen.Count < 200)
            {
                foreach (Element next in PipeLinks.EndsOf(queue.Dequeue()).Select(PipeLinks.Mate).Where(m => m != null).Select(m => m.Owner))
                {
                    if (!seen.Add(next.Id.GetValue()) || !(next is Pipe || PipeLinks.IsPart(next)))
                    {
                        continue;
                    }

                    if (next is Pipe piece && IsOn(piece, point))
                    {
                        return piece;
                    }

                    queue.Enqueue(next);
                }
            }

            throw new ArgumentException($"The point isn't on pipe {pipe.Id.GetValue()}.");
        }

        private static bool IsOn(Pipe pipe, XYZ point) => ((LocationCurve)pipe.Location).Curve is Line line && line.Distance(point) <= PointTolerance;

        /// <summary>The two ends in line with each other that the pipe goes through.</summary>
        private static (int Back, int Front) StraightEnds(FamilyInstance part)
        {
            List<Connector> ends = PipeLinks.EndsOf(part).Where(c => c.Shape == ConnectorProfileType.Round).ToList();
            foreach (Connector a in ends)
            {
                foreach (Connector b in ends.Where(e => e.Id > a.Id))
                {
                    if (a.CoordinateSystem.BasisZ.DotProduct(b.CoordinateSystem.BasisZ) < -0.9999)
                    {
                        return (a.Id, b.Id);
                    }
                }
            }

            throw new ArgumentException(
                $"'{part.Symbol.FamilyName}' has no two pipe connectors in line, so it doesn't go in the middle of a pipe.");
        }

        private static void Size(Document doc, FamilyInstance part, int end, double diameter)
        {
            Connector connector = End(doc, part, end);
            if (Math.Abs(connector.Radius * 2 - diameter) <= 1e-4)
            {
                return;
            }

            try
            {
                connector.Radius = diameter / 2;
                doc.Regenerate();
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                // The size comes from the type. Reported below.
            }

            double actual = End(doc, part, end).Radius * 2;
            if (Math.Abs(actual - diameter) > 1e-4)
            {
                throw new InvalidOperationException(
                    $"'{part.Symbol.FamilyName}: {part.Symbol.Name}' has a connector of {UnitConversion.ToMillimeters(actual):0.#} mm and the pipe is {UnitConversion.ToMillimeters(diameter):0.#} mm. Use a type of the pipe's size.");
            }
        }

        private static void Align(Document doc, FamilyInstance part, int front, XYZ point, XYZ direction, double rotation)
        {
            XYZ now = End(doc, part, front).CoordinateSystem.BasisZ;
            double angle = now.AngleTo(direction);
            if (angle > 1e-6)
            {
                XYZ axis = now.CrossProduct(direction);

                // Opposite directions have no cross product: turn around any perpendicular, upright when possible.
                axis = axis.GetLength() > 1e-6 ? axis.Normalize()
                    : Math.Abs(direction.Z) < 0.99 ? direction.CrossProduct(XYZ.BasisZ).CrossProduct(direction).Normalize()
                    : XYZ.BasisX;
                Rotate(doc, part, point, axis, angle);
            }

            if (Math.Abs(rotation) > 1e-6)
            {
                Rotate(doc, part, point, direction, rotation * Math.PI / 180);
            }
        }

        private static void Rotate(Document doc, FamilyInstance part, XYZ point, XYZ axis, double angle)
        {
            ElementTransformUtils.RotateElement(doc, part.Id, Line.CreateUnbound(point, axis), angle);
            doc.Regenerate();
        }

        private static bool IsBehind(Pipe pipe, XYZ point, XYZ direction)
        {
            Curve curve = ((LocationCurve)pipe.Location).Curve;
            return ((curve.GetEndPoint(0) + curve.GetEndPoint(1)) / 2 - point).DotProduct(direction) < 0;
        }

        private static void Join(Document doc, Pipe pipe, FamilyInstance part, int partEnd, XYZ cut)
        {
            XYZ target = End(doc, part, partEnd).Origin;
            var location = (LocationCurve)pipe.Location;
            XYZ start = location.Curve.GetEndPoint(0);
            XYZ end = location.Curve.GetEndPoint(1);
            location.Curve = start.DistanceTo(cut) < end.DistanceTo(cut) ? Line.CreateBound(target, end) : Line.CreateBound(start, target);
            doc.Regenerate();
            PipeLinks.EndsOf(pipe).OrderBy(c => c.Origin.DistanceTo(target)).First().ConnectTo(End(doc, part, partEnd));
        }

        private static Connector End(Document doc, FamilyInstance part, int id) => PipeLinks.Get(doc, part.Id, id);
    }
}
