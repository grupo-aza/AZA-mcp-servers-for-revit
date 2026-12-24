using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Services.Families
{
    /// <summary>What to put in a family. Lengths in mm, angles in degrees, positions in the family's own coordinates.</summary>
    public class FamilyContent
    {
        public string Category { get; set; }
        public string PartType { get; set; }
        public List<ParameterSpec> Parameters { get; set; } = new List<ParameterSpec>();
        public List<TypeSpec> Types { get; set; } = new List<TypeSpec>();
        public List<PlaneSpec> Planes { get; set; } = new List<PlaneSpec>();
        public List<SizeSpec> Sizes { get; set; } = new List<SizeSpec>();
        public List<DimensionSpec> Dimensions { get; set; } = new List<DimensionSpec>();
        public List<FormSpec> Forms { get; set; } = new List<FormSpec>();
        public List<ConnectorSpec> Connectors { get; set; } = new List<ConnectorSpec>();
        public List<LineSpec> Lines { get; set; } = new List<LineSpec>();
        public List<RegionSpec> Regions { get; set; } = new List<RegionSpec>();
        public List<TextSpec> Texts { get; set; } = new List<TextSpec>();
    }

    public sealed class ParameterSpec
    {
        public string Name { get; set; }

        /// <summary>One of <see cref="FamilyParameters.Kinds"/>. Null for a parameter the family already has.</summary>
        public string Kind { get; set; }

        public bool Instance { get; set; }
        public JToken Value { get; set; }
        public string Formula { get; set; }
    }

    public sealed class TypeSpec
    {
        public string Name { get; set; }
        public Dictionary<string, JToken> Values { get; set; } = new Dictionary<string, JToken>();
    }

    public sealed class PlaneSpec
    {
        public string Name { get; set; }

        /// <summary>The direction the plane faces: x, y or z.</summary>
        public string Axis { get; set; }

        public double At { get; set; }
    }

    /// <summary>Two reference planes whose distance is a parameter.</summary>
    public sealed class SizeSpec
    {
        public string Parameter { get; set; }
        public string Axis { get; set; }

        /// <summary>Default: true, except for heights.</summary>
        public bool? Centered { get; set; }

        /// <summary>When not centred, the plane it starts from.</summary>
        public string From { get; set; }

        /// <summary>Names of the planes it creates: low and high when centred, otherwise only the far one.</summary>
        public List<string> Names { get; set; }
    }

    public sealed class DimensionSpec
    {
        public List<string> Planes { get; set; }
        public string Parameter { get; set; }
        public bool Equal { get; set; }
    }

    public sealed class FormSpec
    {
        public string Name { get; set; }

        /// <summary>extrusion, revolution, sweep or blend.</summary>
        public string Kind { get; set; }

        public bool Void { get; set; }

        /// <summary>Voids only: the solids it cuts. Default: all.</summary>
        public List<string> Cuts { get; set; }

        /// <summary>Where the profile, or a sweep's path, is drawn. Default: axis z at 0.</summary>
        public WorkPlaneSpec Plane { get; set; } = new WorkPlaneSpec();

        public List<LoopSpec> Profile { get; set; }

        /// <summary>Extrusion and blend: distances from the plane.</summary>
        public Measure From { get; set; }

        public Measure To { get; set; }

        /// <summary>Blend: the profile at the far end.</summary>
        public LoopSpec TopProfile { get; set; }

        /// <summary>Revolution.</summary>
        public PointMm AxisFrom { get; set; }

        public PointMm AxisTo { get; set; }
        public double StartAngle { get; set; }
        public double EndAngle { get; set; } = 360;

        /// <summary>Sweep.</summary>
        public LoopSpec Path { get; set; }

        /// <summary>Name of a material, or of a material parameter.</summary>
        public string Material { get; set; }

        public string Subcategory { get; set; }
        public string VisibleParameter { get; set; }
        public List<string> HideIn { get; set; }
    }

    public sealed class WorkPlaneSpec
    {
        public string Axis { get; set; } = "z";
        public double At { get; set; }

        /// <summary>A reference plane, instead of axis and at. What is drawn on it moves with it.</summary>
        public string Name { get; set; }
    }

    /// <summary>Points joined in order, or a circle.</summary>
    public sealed class LoopSpec
    {
        public List<PathPoint> Points { get; set; }
        public PointMm Center { get; set; }
        public Measure Diameter { get; set; }
    }

    public sealed class PathPoint
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }

        /// <summary>Makes an arc to the next point, passing here.</summary>
        public PointMm Via { get; set; }
    }

    public sealed class ConnectorSpec
    {
        public string Form { get; set; }

        /// <summary>The way out of the piece. Picks the flat face that looks there.</summary>
        public PointMm Direction { get; set; }

        /// <summary>Picks among several faces that look the same way.</summary>
        public PointMm At { get; set; }

        public Measure Diameter { get; set; }
        public string System { get; set; }

        /// <summary>in, out or both, seen from the piece.</summary>
        public string Flow { get; set; } = "both";

        /// <summary>Position in this list of the connector where the flow goes on.</summary>
        public int? LinkedTo { get; set; }
    }

    public sealed class LineSpec
    {
        /// <summary>plan, front or side. Not used in 2D families.</summary>
        public string View { get; set; } = "plan";

        public List<PathPoint> Points { get; set; }
        public bool Closed { get; set; }
        public PointMm Center { get; set; }
        public Measure Diameter { get; set; }
        public string Subcategory { get; set; }
        public string VisibleParameter { get; set; }
        public List<string> HideIn { get; set; }
    }

    public sealed class RegionSpec
    {
        public List<LoopSpec> Loops { get; set; }
        public string Type { get; set; }
    }

    public sealed class TextSpec
    {
        public string Text { get; set; }
        public PointMm At { get; set; }
        public double? Size { get; set; }
        public string Align { get; set; }
    }

    /// <summary>A number, or the name of the family parameter that holds it.</summary>
    [JsonConverter(typeof(Converter))]
    public sealed class Measure
    {
        public double Number { get; set; }
        public string Parameter { get; set; }

        private sealed class Converter : JsonConverter
        {
            public override bool CanWrite => false;

            public override bool CanConvert(Type type) => type == typeof(Measure);

            public override object ReadJson(JsonReader reader, Type type, object existing, JsonSerializer serializer)
            {
                JToken token = JToken.Load(reader);
                switch (token.Type)
                {
                    case JTokenType.Null: return null;
                    case JTokenType.Integer:
                    case JTokenType.Float: return new Measure { Number = token.Value<double>() };
                    case JTokenType.String: return new Measure { Parameter = token.Value<string>().Trim() };
                    default: throw new JsonSerializationException($"'{token}' is neither a number nor the name of a parameter.");
                }
            }

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) =>
                throw new NotSupportedException();
        }
    }
}
