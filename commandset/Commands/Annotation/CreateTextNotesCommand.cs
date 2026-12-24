using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Annotation
{
    public sealed class CreateTextNotesRequest
    {
        public long? ViewId { get; set; }
        public List<NewTextNote> Notes { get; set; }
    }

    public sealed class NewTextNote
    {
        public string Text { get; set; }
        public PointMm Position { get; set; }
        public long? TypeId { get; set; }
        public double? Width { get; set; }
        public string Align { get; set; }
        public double Rotation { get; set; }
    }

    public class CreateTextNotesCommand : ModelCommand<CreateTextNotesRequest>
    {
        public override string CommandName => "create_text_notes";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public CreateTextNotesCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, CreateTextNotesRequest request)
        {
            CheckCount(request.Notes, "notes", 200);
            View view = ModelLookup.ViewOrOpen(app, doc, request.ViewId);
            var plane = new ViewPlane(view);
            List<TextNote> created = null;
            Change(doc, "Create text notes", () => created = ForEach(request.Notes, "Note", n => Write(doc, view, plane, n)));
            return new
            {
                success = true,
                view = new { id = view.Id.GetValue(), name = view.Name },
                notes = created.Select(n => new { id = n.Id.GetValue(), type = n.TextNoteType.Name })
            };
        }

        private static TextNote Write(Document doc, View view, ViewPlane plane, NewTextNote request)
        {
            if (string.IsNullOrWhiteSpace(request.Text) || request.Position == null)
            {
                throw new ArgumentException("A note needs text and position.");
            }

            ElementId type = request.TypeId.HasValue
                ? ModelLookup.Get<TextNoteType>(doc, request.TypeId.Value, "a text type").Id
                : doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType);
            var options = new TextNoteOptions(type)
            {
                HorizontalAlignment =
                    request.Align == "center" ? HorizontalTextAlignment.Center
                    : request.Align == "right" ? HorizontalTextAlignment.Right
                    : HorizontalTextAlignment.Left,
                Rotation = request.Rotation * Math.PI / 180
            };

            // Revit separates paragraphs with a carriage return alone.
            string text = request.Text.Replace("\r\n", "\r").Replace('\n', '\r');
            XYZ position = plane.Place(request.Position);
            if (!request.Width.HasValue)
            {
                return TextNote.Create(doc, view.Id, position, text, options);
            }

            double width = request.Width.Value / 304.8;
            double least = TextElement.GetMinimumAllowedWidth(doc, type);
            double most = TextElement.GetMaximumAllowedWidth(doc, type);
            return width >= least && width <= most
                ? TextNote.Create(doc, view.Id, position, width, text, options)
                : throw new ArgumentException(
                    $"With this text type, width must be from {UnitConversion.ToMillimeters(least):0.#} to {UnitConversion.ToMillimeters(most):0.#} mm on paper.");
        }
    }
}
