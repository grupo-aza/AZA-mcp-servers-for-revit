using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Services.Families
{
    /// <summary>The parameters and types of a family that is open for editing.</summary>
    public sealed class FamilyParameters
    {
        public static readonly string[] Kinds =
        {
            "length", "angle", "number", "integer", "yesNo", "text", "material", "area", "volume", "pipeSize", "url"
        };

        private readonly Document _doc;
        private readonly FamilyManager _manager;

        public FamilyParameters(Document doc)
        {
            _doc = doc;
            _manager = doc.FamilyManager;
        }

        public IEnumerable<FamilyParameter> All => _manager.GetParameters();

        public FamilyParameter TryFind(string name) =>
            All.FirstOrDefault(p => p.Definition.Name == name)
            ?? All.FirstOrDefault(p => string.Equals(p.Definition.Name, name, StringComparison.CurrentCultureIgnoreCase));

        public FamilyParameter Find(string name) => TryFind(name) ?? throw new ArgumentException(
            $"The family has no parameter '{name}'. It has: {string.Join(", ", All.Select(p => p.Definition.Name).OrderBy(n => n))}.");

        public FamilyParameter Add(ParameterSpec spec)
        {
            FamilyParameter existing = TryFind(spec.Name);
            if (existing != null)
            {
                return existing;
            }

            if (string.IsNullOrWhiteSpace(spec.Name) || spec.Kind == null)
            {
                throw new ArgumentException($"The family has no parameter '{spec.Name}'. To create it, give its kind: {string.Join(", ", Kinds)}.");
            }

#if REVIT2022_OR_GREATER
            (ForgeTypeId type, ForgeTypeId group) = Describe(spec.Kind);
#else
            (ParameterType type, BuiltInParameterGroup group) = Describe(spec.Kind);
#endif
            return _manager.AddParameter(spec.Name.Trim(), group, type, spec.Instance);
        }

#if REVIT2022_OR_GREATER
        private static (ForgeTypeId, ForgeTypeId) Describe(string kind)
        {
            switch (kind)
            {
                case "length": return (SpecTypeId.Length, GroupTypeId.Geometry);
                case "angle": return (SpecTypeId.Angle, GroupTypeId.Geometry);
                case "area": return (SpecTypeId.Area, GroupTypeId.Geometry);
                case "volume": return (SpecTypeId.Volume, GroupTypeId.Geometry);
                case "pipeSize": return (SpecTypeId.PipeSize, GroupTypeId.Geometry);
                case "number": return (SpecTypeId.Number, GroupTypeId.General);
                case "integer": return (SpecTypeId.Int.Integer, GroupTypeId.General);
                case "yesNo": return (SpecTypeId.Boolean.YesNo, GroupTypeId.Graphics);
                case "text": return (SpecTypeId.String.Text, GroupTypeId.IdentityData);
                case "url": return (SpecTypeId.String.Url, GroupTypeId.IdentityData);
                case "material": return (SpecTypeId.Reference.Material, GroupTypeId.Materials);
                default: throw UnknownKind(kind);
            }
        }
#else
        private static (ParameterType, BuiltInParameterGroup) Describe(string kind)
        {
            switch (kind)
            {
                case "length": return (ParameterType.Length, BuiltInParameterGroup.PG_GEOMETRY);
                case "angle": return (ParameterType.Angle, BuiltInParameterGroup.PG_GEOMETRY);
                case "area": return (ParameterType.Area, BuiltInParameterGroup.PG_GEOMETRY);
                case "volume": return (ParameterType.Volume, BuiltInParameterGroup.PG_GEOMETRY);
                case "pipeSize": return (ParameterType.PipeSize, BuiltInParameterGroup.PG_GEOMETRY);
                case "number": return (ParameterType.Number, BuiltInParameterGroup.PG_GENERAL);
                case "integer": return (ParameterType.Integer, BuiltInParameterGroup.PG_GENERAL);
                case "yesNo": return (ParameterType.YesNo, BuiltInParameterGroup.PG_GRAPHICS);
                case "text": return (ParameterType.Text, BuiltInParameterGroup.PG_IDENTITY_DATA);
                case "url": return (ParameterType.URL, BuiltInParameterGroup.PG_IDENTITY_DATA);
                case "material": return (ParameterType.Material, BuiltInParameterGroup.PG_MATERIALS);
                default: throw UnknownKind(kind);
            }
        }
#endif

        private static ArgumentException UnknownKind(string kind) =>
            new ArgumentException($"'{kind}' is not a kind of parameter. Use one of: {string.Join(", ", Kinds)}.");

        /// <summary>Sets the parameter in the current type.</summary>
        public void Set(FamilyParameter parameter, JToken value)
        {
            string name = parameter.Definition.Name;
            if (parameter.IsDeterminedByFormula)
            {
                throw new ArgumentException($"'{name}' has the formula {parameter.Formula}, so it can't be given a value.");
            }

            bool isNumber = value.Type == JTokenType.Integer || value.Type == JTokenType.Float;
            switch (parameter.StorageType)
            {
                case StorageType.Double when isNumber:
                    _manager.Set(parameter, ToInternal(parameter, value.Value<double>()));
                    return;
                case StorageType.Integer when value.Type == JTokenType.Boolean:
                    _manager.Set(parameter, value.Value<bool>() ? 1 : 0);
                    return;
                case StorageType.Integer when value.Type == JTokenType.Integer:
                    _manager.Set(parameter, value.Value<int>());
                    return;
                case StorageType.String:
                    _manager.Set(parameter, value.Type == JTokenType.Null ? "" : value.ToString());
                    return;
                case StorageType.ElementId when IsMaterial(parameter):
                    _manager.Set(parameter, FindOrAddMaterial(value.Value<string>()));
                    return;
                case StorageType.ElementId when value.Type == JTokenType.Integer:
                    _manager.Set(parameter, value.Value<long>().ToRevitElementId());
                    return;
                default:
                    throw new ArgumentException($"'{value}' doesn't fit the parameter '{name}', which holds a {parameter.StorageType}.");
            }
        }

        /// <summary>The value in a type, in the units the tools use, or null when it has none.</summary>
        public object Read(FamilyParameter parameter, FamilyType type)
        {
            if (type == null || !type.HasValue(parameter))
            {
                return null;
            }

            switch (parameter.StorageType)
            {
                case StorageType.Double:
                    double value = type.AsDouble(parameter) ?? 0;
                    return Math.Round(value * Factor(parameter), 3);
                case StorageType.Integer:
                    int whole = type.AsInteger(parameter) ?? 0;
                    return IsYesNo(parameter) ? (object)(whole != 0) : whole;
                case StorageType.String:
                    return type.AsString(parameter);
                case StorageType.ElementId:
                    ElementId id = type.AsElementId(parameter);
                    return id == null || id == ElementId.InvalidElementId ? null : _doc.GetElement(id)?.Name ?? id.GetValue().ToString();
                default:
                    return null;
            }
        }

        public double ToInternal(FamilyParameter parameter, double value) => value / Factor(parameter);

        public ElementId FindOrAddMaterial(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("A material needs a name.");
            }

            Element existing = new FilteredElementCollector(_doc).OfClass(typeof(Material))
                .FirstOrDefault(m => string.Equals(m.Name, name.Trim(), StringComparison.CurrentCultureIgnoreCase));
            if (existing != null)
            {
                return existing.Id;
            }

            // Revit makes new materials black, which hides the shape. In a project, its own material of that name wins.
            ElementId id = Material.Create(_doc, name.Trim());
            ((Material)_doc.GetElement(id)).Color = new Color(190, 190, 185);
            return id;
        }

        /// <summary>From Revit's internal unit to the tools': mm, degrees, m² and m³. Other quantities stay as Revit shows them.</summary>
        private static double Factor(FamilyParameter parameter)
        {
#if REVIT2022_OR_GREATER
            ForgeTypeId spec = parameter.Definition.GetDataType();
            if (!UnitUtils.IsMeasurableSpec(spec))
            {
                return 1;
            }

            bool Takes(ForgeTypeId u) => UnitUtils.IsValidUnit(spec, u);
            ForgeTypeId unit = Takes(UnitTypeId.Millimeters) ? UnitTypeId.Millimeters
                : Takes(UnitTypeId.Degrees) ? UnitTypeId.Degrees
                : Takes(UnitTypeId.SquareMeters) ? UnitTypeId.SquareMeters
                : Takes(UnitTypeId.CubicMeters) ? UnitTypeId.CubicMeters
                : parameter.GetUnitTypeId();
#else
            UnitType spec = parameter.Definition.UnitType;
            if (spec == UnitType.UT_Undefined || spec == UnitType.UT_Number)
            {
                return 1;
            }

            bool Takes(DisplayUnitType u) => UnitUtils.IsValidDisplayUnit(spec, u);
            DisplayUnitType unit = Takes(DisplayUnitType.DUT_MILLIMETERS) ? DisplayUnitType.DUT_MILLIMETERS
                : Takes(DisplayUnitType.DUT_DECIMAL_DEGREES) ? DisplayUnitType.DUT_DECIMAL_DEGREES
                : Takes(DisplayUnitType.DUT_SQUARE_METERS) ? DisplayUnitType.DUT_SQUARE_METERS
                : Takes(DisplayUnitType.DUT_CUBIC_METERS) ? DisplayUnitType.DUT_CUBIC_METERS
                : parameter.DisplayUnitType;
#endif
            return UnitUtils.ConvertFromInternalUnits(1, unit);
        }

        public static bool IsMaterial(FamilyParameter parameter) =>
#if REVIT2022_OR_GREATER
            parameter.Definition.GetDataType() == SpecTypeId.Reference.Material;
#else
            parameter.Definition.ParameterType == ParameterType.Material;
#endif

        private static bool IsYesNo(FamilyParameter parameter) =>
#if REVIT2022_OR_GREATER
            parameter.Definition.GetDataType() == SpecTypeId.Boolean.YesNo;
#else
            parameter.Definition.ParameterType == ParameterType.YesNo;
#endif

        public static string KindOf(FamilyParameter parameter)
        {
#if REVIT2022_OR_GREATER
            ForgeTypeId type = parameter.Definition.GetDataType();
            if (SpecUtils.IsSpec(type))
            {
                return LabelUtils.GetLabelForSpec(type);
            }

            return parameter.StorageType.ToString();
#else
            return LabelUtils.GetLabelFor(parameter.Definition.ParameterType);
#endif
        }
    }
}
