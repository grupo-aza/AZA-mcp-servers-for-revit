using Autodesk.Revit.DB;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Services.Families
{
    /// <summary>Describes a family that is open for editing. Lengths in mm.</summary>
    internal static class FamilyReport
    {
        private const int MaxListed = 200;

        public static object Describe(Document doc)
        {
            FamilyManager manager = doc.FamilyManager;
            var parameters = new FamilyParameters(doc);
            List<FamilyType> types = manager.Types.Cast<FamilyType>().Where(t => !string.IsNullOrWhiteSpace(t.Name)).ToList();
            List<FamilyParameter> all = parameters.All.OrderBy(p => p.Definition.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

            // Those with nothing in any type are mostly Revit's own, and would bury the rest.
            List<FamilyParameter> used = all
                .Where(p => p.Id.GetValue() > 0 || p.Formula != null || types.Concat(new[] { manager.CurrentType }).Any(t => HasContent(parameters.Read(p, t))))
                .ToList();
            var planes = new FamilyPlanes(doc);
            return new
            {
                category = doc.OwnerFamily.FamilyCategory?.Name,
                partType = PartTypeOf(doc.OwnerFamily),
                hostedOn = doc.OwnerFamily.FamilyPlacementType.ToString(),
                currentType = manager.CurrentType?.Name,
                parameters = used.Select(p => new
                {
                    name = p.Definition.Name,
                    type = FamilyParameters.KindOf(p),
                    instance = p.IsInstance,
                    formula = p.Formula,
                    value = parameters.Read(p, manager.CurrentType)
                }),
                emptyParameters = all.Except(used).Select(p => p.Definition.Name),
                types = types.Take(MaxListed).Select(t => new
                {
                    name = t.Name,
                    values = used.Where(p => !p.IsInstance).Select(p => new { p, value = parameters.Read(p, t) })
                        .Where(v => HasContent(v.value) && !Equals(v.value, parameters.Read(v.p, manager.CurrentType)))
                        .ToDictionary(v => v.p.Definition.Name, v => v.value)
                }),
                planes = planes.All().Select(p => new { id = p.Element.Id.GetValue(), name = p.Name, axis = FamilyGeometry.AxisName(p.Axis), at = Mm(p.At) }),
                dimensions = Of<Dimension>(doc).Select(DescribeDimension).Where(d => d != null).Take(MaxListed),
                forms = Of<GenericForm>(doc).Take(MaxListed).Select(f => DescribeForm(doc, f)),
                connectors = Of<ConnectorElement>(doc).Select(c => DescribeConnector(doc, c)),
                nestedFamilies = Of<FamilyInstance>(doc).Take(MaxListed)
                    .Select(i => new { id = i.Id.GetValue(), family = i.Symbol.FamilyName, type = i.Symbol.Name }),
                lines = Of<CurveElement>(doc).Where(c => c is SymbolicCurve || c is DetailCurve || c is ModelCurve).Take(MaxListed)
                    .Select(c => new { id = c.Id.GetValue(), kind = c.GetType().Name, from = End(c, 0), to = End(c, 1) }),
                texts = Of<TextElement>(doc).Take(MaxListed)
                    .Select(t => new { id = t.Id.GetValue(), text = t.Text.Trim(), at = PointMm.From(t.Coord), isLabel = !(t is TextNote) })
            };
        }

        /// <summary>Size of the solids in the current type, or null when there are none.</summary>
        public static object Size(Document doc)
        {
            List<BoundingBoxXYZ> boxes = Of<GenericForm>(doc).Where(f => f.IsSolid).Select(f => f.get_BoundingBox(null)).Where(b => b != null).ToList();
            return boxes.Count == 0
                ? null
                : new
                {
                    x = Mm(boxes.Max(b => b.Max.X) - boxes.Min(b => b.Min.X)),
                    y = Mm(boxes.Max(b => b.Max.Y) - boxes.Min(b => b.Min.Y)),
                    z = Mm(boxes.Max(b => b.Max.Z) - boxes.Min(b => b.Min.Z))
                };
        }

        public static object Connectors(Document doc) => Of<ConnectorElement>(doc).Select(c => DescribeConnector(doc, c)).ToList();

        private static IEnumerable<T> Of<T>(Document doc) where T : Element =>
            new FilteredElementCollector(doc).WhereElementIsNotElementType().OfType<T>();

        private static bool HasContent(object value) => value != null && !Equals(value, "");

        private static double Mm(double feet) => Math.Round(UnitConversion.ToMillimeters(feet), 2);

        private static string PartTypeOf(Family family)
        {
            Parameter part = family.get_Parameter(BuiltInParameter.FAMILY_CONTENT_PART_TYPE);
            return part != null && part.HasValue && part.AsInteger() >= 0 ? ((PartType)part.AsInteger()).ToString() : null;
        }

        private static object DescribeDimension(Dimension dimension)
        {
            bool severalSegments = dimension.NumberOfSegments > 1;
            string label = OrDefault(() => dimension.FamilyLabel?.Definition.Name);
            bool equal = severalSegments && OrDefault(() => dimension.AreSegmentsEqual);
            if (label == null && !equal && !OrDefault(() => severalSegments
                    ? dimension.Segments.Cast<DimensionSegment>().Any(s => s.IsLocked)
                    : dimension.IsLocked))
            {
                return null;
            }

            return new
            {
                id = dimension.Id.GetValue(),
                parameter = label,
                equal,
                between = dimension.References.Cast<Reference>().Select(r => dimension.Document.GetElement(r.ElementId))
                    .Where(e => e != null).Select(e => e is ReferencePlane || e is Level ? e.Name : e.Id.GetValue().ToString())
            };
        }

        /// <summary>Which of these a dimension has depends on its shape, and Revit throws for the others.</summary>
        private static T OrDefault<T>(Func<T> read)
        {
            try
            {
                return read();
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                return default;
            }
        }

        private static object DescribeForm(Document doc, GenericForm form)
        {
            BoundingBoxXYZ box = form.get_BoundingBox(null);
            var driven = new Dictionary<string, string>();
            foreach (Parameter parameter in form.Parameters)
            {
                FamilyParameter driver = doc.FamilyManager.GetAssociatedFamilyParameter(parameter);
                if (driver != null)
                {
                    driven[parameter.Definition.Name] = driver.Definition.Name;
                }
            }

            ElementId material = form.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM)?.AsElementId();
            return new
            {
                id = form.Id.GetValue(),
                kind = form.GetType().Name,
                isVoid = !form.IsSolid,
                subcategory = form.Subcategory?.Name,
                material = material == null || material == ElementId.InvalidElementId ? null : doc.GetElement(material)?.Name,
                min = box == null ? null : PointMm.From(box.Min),
                max = box == null ? null : PointMm.From(box.Max),
                drivenBy = driven
            };
        }

        private static object DescribeConnector(Document doc, ConnectorElement connector)
        {
            FamilyParameter driver = new[] { BuiltInParameter.CONNECTOR_DIAMETER, BuiltInParameter.CONNECTOR_RADIUS }
                .Select(p => connector.get_Parameter(p))
                .Where(p => p != null)
                .Select(p => doc.FamilyManager.GetAssociatedFamilyParameter(p))
                .FirstOrDefault(p => p != null);
            XYZ direction = connector.CoordinateSystem.BasisZ;
            return new
            {
                id = connector.Id.GetValue(),
                domain = connector.Domain.ToString(),
                system = connector.Domain == Domain.DomainPiping || connector.Domain == Domain.DomainHvac ? connector.SystemClassification.ToString() : null,
                at = PointMm.From(connector.Origin),
                direction = new { x = Math.Round(direction.X, 4), y = Math.Round(direction.Y, 4), z = Math.Round(direction.Z, 4) },
                diameter = connector.Shape == ConnectorProfileType.Round ? Mm(connector.Radius * 2) : (double?)null,
                diameterParameter = driver?.Definition.Name,
                linkedTo = connector.GetLinkedConnectorElement()?.Id.GetValue()
            };
        }

        private static PointMm End(CurveElement curve, int end) =>
            curve.GeometryCurve.IsBound ? PointMm.From(curve.GeometryCurve.GetEndPoint(end)) : null;
    }
}
