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
        public int Digits { get; set; } = 2;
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
            if (request.Digits < 1 || request.Digits > 6)
            {
                throw new ArgumentException("digits must be from 1 to 6.");
            }

            ElementId parameter = FindParameter(all, request.ParameterName);
            var names = all.ToDictionary(p => p.Id.GetValue(), p => ParameterOf(p, parameter)?.AsString());
            foreach (StackGroup group in request.Groups)
            {
                CheckCount(group.SystemTypes, "systemTypes", 20);
                string prefix = group.Prefix ?? "";
                List<Pipe> pipes = PipeLinks.PipesOf(doc, PipeLinks.SystemTypes(doc, group.SystemTypes)).ToList();
                List<Pipe> vertical = pipes.Where(PipeLinks.IsVertical).ToList();
                List<StackNumbering.Stack> found = StackNumbering.Group(vertical.Select(p => Describe(p, names[p.Id.GetValue()])), request.MinHeight);
                var own = new HashSet<long>(found.SelectMany(s => s.Pieces).Select(p => p.Id));

                // Without a prefix the system tells the stacks apart, so each group has its own 01.
                IEnumerable<long> others = prefix.Length > 0 ? names.Keys : pipes.Select(p => p.Id.GetValue());
                StackNumbering.Name(
                    found, prefix, request.Digits, request.StartOver,
                    others.Where(id => !own.Contains(id) && !string.IsNullOrWhiteSpace(names[id])).Select(id => names[id].Trim()).ToList());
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
                            Write(doc.GetElement(piece.Id.ToRevitElementId()), parameter, stack.Name);
                        }
                    }
                });
            }

            return new
            {
                success = true,
                parameterId = parameter.GetValue(),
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

        /// <summary>
        /// A project can have several parameters with the same name, and Revit's own lookup returns any of them.
        /// The one people filled in is the one they use.
        /// </summary>
        private static ElementId FindParameter(List<Pipe> pipes, string nameOrId)
        {
            bool isId = long.TryParse(nameOrId, out long id);
            var found = pipes
                .SelectMany(p => isId ? p.Parameters.Cast<Parameter>().Where(q => q.Id.GetValue() == id) : p.GetParameters(nameOrId))
                .Where(p => p.StorageType == StorageType.String && !p.IsReadOnly)
                .GroupBy(p => p.Id.GetValue())
                .Select(g => new { Id = g.Key, Filled = g.Count(p => !string.IsNullOrWhiteSpace(p.AsString())) })
                .ToList();
            if (found.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Pipes have no text parameter '{nameOrId}' that can be changed in this project. Give parameterName, or ask the user to add it to the project.");
            }

            var used = found.Where(p => p.Filled > 0).ToList();
            var choice = found.Count == 1 ? found[0] : used.Count == 1 ? used[0] : null;
            if (choice == null)
            {
                throw new InvalidOperationException(
                    $"Pipes have {found.Count} parameters called '{nameOrId}'. Ask the user which one to use and send its id as parameterName: " +
                    string.Join("; ", found.Select(p => $"{p.Id}, filled in {p.Filled} pipe(s)")) + ".");
            }

            return choice.Id.ToRevitElementId();
        }

        private static Parameter ParameterOf(Element pipe, ElementId id) =>
            pipe.Parameters.Cast<Parameter>().FirstOrDefault(p => p.Id == id);

        private static void Write(Element pipe, ElementId parameterId, string name)
        {
            Parameter parameter = ParameterOf(pipe, parameterId);
            if (parameter == null || parameter.IsReadOnly)
            {
                throw new InvalidOperationException($"Pipe {pipe.Id.GetValue()} doesn't let this parameter be changed. It may be in a group.");
            }

            if (parameter.AsString() != name && !parameter.Set(name))
            {
                throw new InvalidOperationException($"Revit didn't accept '{name}' for pipe {pipe.Id.GetValue()}.");
            }
        }
    }
}
