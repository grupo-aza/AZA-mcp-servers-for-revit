using Autodesk.Revit.DB;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    /// <summary>One layer of a wall, floor, roof or ceiling type.</summary>
    public sealed class TypeLayer
    {
        public string Function { get; set; }

        /// <summary>In mm.</summary>
        public double Thickness { get; set; }

        /// <summary>Name or id. Without one, the layer takes the material of its category.</summary>
        public string Material { get; set; }

        /// <summary>Whether it is between the core boundaries.</summary>
        public bool? Core { get; set; }

        /// <summary>The layer that changes thickness in a floor or roof with a slope on top.</summary>
        public bool Variable { get; set; }
    }

    internal static class TypeLayers
    {
        private static readonly Dictionary<string, MaterialFunctionAssignment> Functions = new Dictionary<string, MaterialFunctionAssignment>
        {
            ["structure"] = MaterialFunctionAssignment.Structure,
            ["substrate"] = MaterialFunctionAssignment.Substrate,
            ["insulation"] = MaterialFunctionAssignment.Insulation,
            ["finish1"] = MaterialFunctionAssignment.Finish1,
            ["finish2"] = MaterialFunctionAssignment.Finish2,
            ["membrane"] = MaterialFunctionAssignment.Membrane,
            ["structuralDeck"] = MaterialFunctionAssignment.StructuralDeck
        };

        public static object Describe(HostObjAttributes type)
        {
            CompoundStructure structure = type.GetCompoundStructure();
            return new
            {
                typeId = type.Id.GetValue(),
                name = type.Name,
                category = type.Category?.Name,
                thickness = structure == null ? (double?)null : Mm(structure.GetWidth()),
                variesWithHeight = structure?.IsVerticallyHomogeneous() == false ? true : (bool?)null,
                layers = structure?.GetLayers().Select((layer, i) => new
                {
                    function = Functions.FirstOrDefault(f => f.Value == layer.Function).Key,
                    thickness = Mm(layer.Width),
                    material = type.Document.GetElement(layer.MaterialId)?.Name,
                    materialId = layer.MaterialId.GetValue() > 0 ? layer.MaterialId.GetValue() : (long?)null,
                    core = structure.IsCoreLayer(i),
                    variable = structure.VariableLayerIndex == i ? true : (bool?)null
                })
            };
        }

        public static void Set(HostObjAttributes type, List<TypeLayer> layers)
        {
            Document doc = type.Document;
            CompoundStructure structure = type.GetCompoundStructure() ?? throw new ArgumentException($"'{type.Name}' has no layers.");
            if (!structure.IsVerticallyHomogeneous())
            {
                throw new ArgumentException($"The layers of '{type.Name}' change along its height, which this tool would lose. Change it in Revit.");
            }

            List<Material> materials = new FilteredElementCollector(doc).OfClass(typeof(Material)).Cast<Material>().OrderBy(m => m.Name).ToList();
            structure.SetLayers(layers.Select(l => new CompoundStructureLayer(
                l.Thickness / 304.8,
                FunctionOf(l),
                string.IsNullOrWhiteSpace(l.Material) ? ElementId.InvalidElementId : ModelLookup.Match(materials, l.Material, "material").Id)).ToList());

            (int first, int last) = CoreOf(layers);
            structure.SetNumberOfShellLayers(ShellLayerType.Exterior, first);
            structure.SetNumberOfShellLayers(ShellLayerType.Interior, layers.Count - 1 - last);

            int variable = layers.FindIndex(l => l.Variable);
            if (variable >= 0 && !structure.CanLayerBeVariable(variable))
            {
                throw new ArgumentException($"Layer {variable + 1} can't have a variable thickness in '{type.Name}'.");
            }

            structure.VariableLayerIndex = variable;
            int main = layers.FindIndex(l => l.Function == "structure");
            structure.StructuralMaterialIndex = main >= 0 && structure.CanLayerBeStructuralMaterial(main) ? main : -1;
            if (!structure.IsValid(doc, out IDictionary<int, CompoundStructureError> errors, out IDictionary<int, int> _))
            {
                throw new ArgumentException(
                    $"Revit doesn't accept these layers: {string.Join("; ", errors.Select(e => $"layer {e.Key + 1}: {e.Value}"))}.");
            }

            type.SetCompoundStructure(structure);
        }

        private static double Mm(double feet) => Math.Round(UnitConversion.ToMillimeters(feet), 2);

        private static MaterialFunctionAssignment FunctionOf(TypeLayer layer)
        {
            if (!Functions.TryGetValue(layer.Function ?? "", out MaterialFunctionAssignment function) || layer.Function == "structuralDeck")
            {
                throw new ArgumentException($"'{layer.Function}' is not a function this tool can give to a layer.");
            }

            if ((function == MaterialFunctionAssignment.Membrane) != (layer.Thickness <= 0))
            {
                throw new ArgumentException("Membranes have thickness 0, and every other layer more than 0.");
            }

            return function;
        }

        /// <summary>First and last layer of the core: the ones marked, or else the structure, or else all.</summary>
        private static (int First, int Last) CoreOf(List<TypeLayer> layers)
        {
            Predicate<TypeLayer> inCore = layers.Any(l => l.Core == true) ? l => l.Core == true : (Predicate<TypeLayer>)(l => l.Function == "structure");
            int first = layers.FindIndex(inCore);
            int last = layers.FindLastIndex(inCore);
            if (first < 0)
            {
                return (0, layers.Count - 1);
            }

            return layers.Skip(first).Take(last - first + 1).All(l => l.Core != false)
                ? (first, last)
                : throw new ArgumentException("The core's layers must be next to each other.");
        }
    }
}
