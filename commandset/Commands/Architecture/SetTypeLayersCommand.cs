using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Architecture
{
    public sealed class SetTypeLayersRequest
    {
        public List<TypeLayersChange> Types { get; set; }
    }

    public sealed class TypeLayersChange
    {
        public long TypeId { get; set; }

        /// <summary>Makes a new type with this name and leaves the given one alone.</summary>
        public string NewName { get; set; }

        /// <summary>Has to be asked for, because it changes every element of the type.</summary>
        public bool ChangeOriginal { get; set; }

        public List<TypeLayer> Layers { get; set; }
    }

    public class SetTypeLayersCommand : ModelCommand<SetTypeLayersRequest>
    {
        public override string CommandName => "set_type_layers";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public SetTypeLayersCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, SetTypeLayersRequest request)
        {
            CheckCount(request.Types, "types", 50);
            List<HostObjAttributes> types = null;
            Change(doc, "Set type layers", () => types = ForEach(request.Types, "Type", change => Apply(doc, change)));
            return new { success = true, types = types.Select(TypeLayers.Describe) };
        }

        private static HostObjAttributes Apply(Document doc, TypeLayersChange change)
        {
            var type = ModelLookup.Get<HostObjAttributes>(doc, change.TypeId, "a wall, floor, roof or ceiling type");
            bool copy = !string.IsNullOrWhiteSpace(change.NewName);
            if (copy == change.ChangeOriginal)
            {
                throw new ArgumentException("Give newName to make a new type, or changeOriginal to change every element that has this one.");
            }

            CheckCount(change.Layers, "layers", 50);
            if (copy)
            {
                type = (HostObjAttributes)type.Duplicate(change.NewName.Trim());
            }

            TypeLayers.Set(type, change.Layers);
            return type;
        }
    }
}
