using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Services.Mep;
using RevitMCPCommandSet.Utils;
using PointMm = RevitMCPCommandSet.Services.Mep.PointMm;

namespace RevitMCPCommandSet.Commands.Mep
{
    public sealed class NumberStacksRequest
    {
        public List<StackGroup> Groups { get; set; }
        public string ParameterName { get; set; } = "Coluna";
        public double MinHeight { get; set; } = 2000;
        public bool StartOver { get; set; }
    }

    public sealed class StackGroup
    {
        public List<string> SystemTypes { get; set; }
        public string Prefix { get; set; }
    }

    /// <summary>Gives every piece of a stack, on every floor, the same name in a text parameter.</summary>
    public class NumberStacksCommand : ModelCommand<NumberStacksRequest>
    {
        public override string CommandName => "number_stacks";

        protected override ModelAccess GetModelAccess(Newtonsoft.Json.Linq.JObject parameters) => ModelAccess.Changes;

        public NumberStacksCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override object Run(UIApplication app, Document doc, NumberStacksRequest request)
        {
            CheckCount(request.Groups, "groups", 20);
            var stacks = new List<StackNumbering.Stack>();
            List<Pipe> all = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>().ToList();
            var names = all.ToDictionary(p => p.Id.GetValue(), p => p.LookupParameter(request.ParameterName)?.AsString());
            foreach (StackGroup group in request.Groups)
            {
                CheckCount(group.SystemTypes, "systemTypes", 20);
                if (string.IsNullOrWhiteSpace(group.Prefix))
                {
                    throw new ArgumentException("Each group needs a prefix, such as 'TQ-'.");
                }

                List<Pipe> vertical = PipeLinks.PipesOf(doc, PipeLinks.SystemTypes(doc, group.SystemTypes)).Where(PipeLinks.IsVertical).ToList();
                List<StackNumbering.Stack> found = StackNumbering.Group(vertical.Select(p => Describe(p, names[p.Id.GetValue()])), request.MinHeight);
                var own = new HashSet<long>(found.SelectMany(s => s.Pieces).Select(p => p.Id));
                StackNumbering.Name(
                    found, group.Prefix, request.StartOver,
                    names.Where(n => !own.Contains(n.Key) && !string.IsNullOrWhiteSpace(n.Value)).Select(n => n.Value.Trim()));
                foreach (StackNumbering.Piece piece in found.SelectMany(s => s.Pieces.Select(p => { p.Name = s.Name; return p; })))
                {
                    names[piece.Id] = piece.Name ?? names[piece.Id];
                }

                stacks.AddRange(found);
            }

            List<StackNumbering.Stack> named = stacks.Where(s => s.Name != null).ToList();
            if (named.Count > 0)
            {
                Change(doc, "Number stacks", () =>
                {
                    foreach (StackNumbering.Stack stack in named)
                    {
                        foreach (StackNumbering.Piece piece in stack.Pieces)
                        {
                            Write(doc.GetElement(piece.Id.ToRevitElementId()), request.ParameterName, stack.Name);
                        }
                    }
                });
            }

            return new
            {
                success = true,
                stacks = named.Select(s => new
                {
                    name = s.Name,
                    before = s.OldNames,
                    x = Math.Round(s.Pieces[0].X),
                    y = Math.Round(s.Pieces[0].Y),
                    bottom = Math.Round(s.Bottom),
                    top = Math.Round(s.Top),
                    pipeIds = s.Pieces.Select(p => p.Id)
                }),
                conflicts = stacks.Where(s => s.Name == null).Select(s => new
                {
                    names = s.OldNames,
                    x = Math.Round(s.Pieces[0].X),
                    y = Math.Round(s.Pieces[0].Y),
                    pipeIds = s.Pieces.Select(p => p.Id)
                })
            };
        }

        private static StackNumbering.Piece Describe(Pipe pipe, string name)
        {
            List<PointMm> ends = PipeLinks.EndsOf(pipe).Select(c => PointMm.From(c.Origin)).ToList();
            return new StackNumbering.Piece
            {
                Id = pipe.Id.GetValue(),
                X = ends[0].X,
                Y = ends[0].Y,
                Bottom = ends.Min(e => e.Z),
                Top = ends.Max(e => e.Z),
                Name = name
            };
        }

        private static void Write(Element pipe, string parameterName, string name)
        {
            Parameter parameter = pipe.LookupParameter(parameterName) ?? throw new InvalidOperationException(
                $"Pipes have no parameter '{parameterName}' in this project. Give parameterName, or ask the user to add it to the project.");
            if (parameter.StorageType != StorageType.String || parameter.IsReadOnly)
            {
                throw new InvalidOperationException($"'{parameterName}' isn't a text parameter that can be changed.");
            }

            if (parameter.AsString() != name && !parameter.Set(name))
            {
                throw new InvalidOperationException($"Revit didn't accept '{name}' for pipe {pipe.Id.GetValue()}.");
            }
        }
    }
}
