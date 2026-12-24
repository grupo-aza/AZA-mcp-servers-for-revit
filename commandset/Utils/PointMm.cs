using Autodesk.Revit.DB;
using Newtonsoft.Json;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>A point or vector in mm, as the tools exchange them.</summary>
    public sealed class PointMm
    {
        [JsonProperty("x")]
        public double X { get; set; }

        [JsonProperty("y")]
        public double Y { get; set; }

        [JsonProperty("z")]
        public double Z { get; set; }

        public XYZ ToXyz() => new XYZ(X / 304.8, Y / 304.8, Z / 304.8);

        public static PointMm From(XYZ point) => new PointMm
        {
            X = Math.Round(UnitConversion.ToMillimeters(point.X), 1),
            Y = Math.Round(UnitConversion.ToMillimeters(point.Y), 1),
            Z = Math.Round(UnitConversion.ToMillimeters(point.Z), 1)
        };
    }
}
