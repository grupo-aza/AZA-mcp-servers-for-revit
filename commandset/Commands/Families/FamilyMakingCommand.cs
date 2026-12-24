using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Commands.Files;
using RevitMCPCommandSet.Services.Families;
using RevitMCPCommandSet.Utils;

namespace RevitMCPCommandSet.Commands.Families
{
    public class FamilyMakingRequest : FamilyContent
    {
        public string Folder { get; set; }
        public bool Overwrite { get; set; }

        /// <summary>Build it, show it and throw it away.</summary>
        public bool OnlyPreview { get; set; }

        /// <summary>Length of the picture's longer side.</summary>
        public int Pixels { get; set; } = 900;
    }

    /// <summary>What making and changing a family share: try every type, take a picture, save the file and load it.</summary>
    public abstract class FamilyMakingCommand<TRequest> : ModelCommand<TRequest> where TRequest : FamilyMakingRequest, new()
    {
        private const string FolderName = "Familias";

        protected FamilyMakingCommand(UIApplication uiApp) : base(uiApp)
        {
        }

        protected override ModelAccess GetModelAccess(JObject parameters) =>
            parameters["onlyPreview"]?.Value<bool?>() == true ? ModelAccess.ReadOnly : ModelAccess.Changes;

        /// <param name="name">Of the family in the project and of its file.</param>
        /// <param name="open">Opens the family to work on. It is closed here.</param>
        /// <param name="prepare">Runs before drawing, in the same transaction.</param>
        protected static object Make(Document doc, TRequest request, string name, bool isCreation, Func<Document> open, Action<Document> prepare = null)
        {
            ExportFolder folder = null;
            string file = name + ".rfa";
            try
            {
                if (!request.OnlyPreview)
                {
                    folder = new ExportFolder(request.Folder ?? ModelFiles.DefaultFolder(doc, FolderName), request.Overwrite);
                    folder.CheckFree(new[] { file });
                }

                List<object> sizes;
                ViewImage image;
                object connectors;
                List<string> notes;
                Document family = open();
                try
                {
                    var builder = Build(family, request, isCreation, prepare);
                    sizes = TryTypes(family);
                    builder.CheckLocks();
                    image = Picture(family, builder.Is2D, request.Pixels);
                    connectors = ToJson(FamilyReport.Connectors(family));
                    notes = builder.Notes;
                    if (folder != null)
                    {
                        family.SaveAs(Path.Combine(folder.Work, file), new SaveAsOptions { OverwriteExistingFile = true, Compact = true });
                    }
                }
                finally
                {
                    family.Close(false);
                }

                object loaded = null;
                string saved = null;
                if (folder != null)
                {
                    bool isInProject = LoadedFamilies.Find(doc, name) != null;
                    Change(doc, "Load family", () =>
                    {
                        if (!doc.LoadFamily(Path.Combine(folder.Work, file), new FamilyLoadOptions(true, true), out Family result) || result == null)
                        {
                            throw new InvalidOperationException($"Revit made the family but couldn't load '{name}' into the project.");
                        }

                        loaded = LoadedFamilies.Describe(doc, result, isInProject ? "updated" : "loaded");
                    });

                    // Revit may have left a backup of the file beside it.
                    foreach (string other in Directory.GetFiles(folder.Work).Where(f => !string.Equals(Path.GetFileName(f), file, StringComparison.OrdinalIgnoreCase)))
                    {
                        File.Delete(other);
                    }

                    saved = folder.Publish().Single();
                }

                return new
                {
                    success = true, family = loaded, file = saved, typesTried = sizes, connectors, notes, width = image.Width, height = image.Height, image = image.Base64
                };
            }
            finally
            {
                folder?.Dispose();
            }
        }

        private static FamilyBuilder Build(Document family, TRequest request, bool isCreation, Action<Document> prepare)
        {
            FamilyBuilder builder = null;
            Change(family, "Draw family", () =>
            {
                prepare?.Invoke(family);
                family.Regenerate();
                builder = new FamilyBuilder(family, request);
                builder.Draw();
            });
            builder.SetTypes(isCreation, work => Change(family, "Family types", work));
            return builder;
        }

        /// <summary>Makes each type current, because Revit only finds out then that its sizes don't work.</summary>
        private static List<object> TryTypes(Document family)
        {
            FamilyManager manager = family.FamilyManager;
            List<FamilyType> types = manager.Types.Cast<FamilyType>().Where(t => !string.IsNullOrWhiteSpace(t.Name)).Take(200).ToList();
            FamilyType first = types.FirstOrDefault();
            var tried = new List<object>();
            foreach (FamilyType type in types.Skip(1).Concat(types.Take(1)))
            {
                string name = type.Name;
                try
                {
                    Change(family, "Try type", () =>
                    {
                        manager.CurrentType = type;
                        family.Regenerate();
                    });
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"The type '{name}' doesn't work with this geometry, so nothing was kept. {ex.Message}", ex);
                }

                object entry = new { type = name, size = FamilyReport.Size(family) };
                if (type == first)
                {
                    tried.Insert(0, entry);
                }
                else
                {
                    tried.Add(entry);
                }
            }

            return tried;
        }

        /// <summary>Shows the piece alone: dimensions, reference planes and connectors would cover it.</summary>
        private static ViewImage Picture(Document family, bool is2D, int pixels)
        {
            pixels = Math.Min(Math.Max(pixels, 256), 2000);
            using (var temporary = new TransactionGroup(family, "Picture"))
            {
                temporary.Start();
                try
                {
                    View view = null;
                    Change(family, "Picture", () =>
                    {
                        view = is2D ? new FamilyPlanes(family).ViewFacing(2) : NewView3D(family);
                        List<ElementId> helpers = new FilteredElementCollector(family).WhereElementIsNotElementType()
                            .Where(e => e is Dimension || e is ReferencePlane || e is Level)
                            .Where(e => !e.IsHidden(view) && e.CanBeHidden(view))
                            .Select(e => e.Id).ToList();
                        if (helpers.Count > 0)
                        {
                            view.HideElements(helpers);
                        }

                        // Revit can't hide connectors, nor some dimensions. They come back with the roll back.
                        family.Delete(new FilteredElementCollector(family).WhereElementIsNotElementType()
                            .Where(e => e is ConnectorElement || e is Dimension && !e.IsHidden(view))
                            .Where(e => DocumentValidation.CanDeleteElement(family, e.Id))
                            .Select(e => e.Id).ToList());
                    });
                    return is2D ? ViewImage.ExportTrimmed(family, view, pixels) : ViewImage.Export(family, view, pixels);
                }
                finally
                {
                    temporary.RollBack();
                }
            }
        }

        private static View3D NewView3D(Document family)
        {
            ViewFamilyType type = new FilteredElementCollector(family).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                .FirstOrDefault(t => t.ViewFamily == ViewFamily.ThreeDimensional)
                ?? throw new InvalidOperationException("This family has no 3D view type.");
            View3D view = View3D.CreateIsometric(family, type.Id);
            view.DetailLevel = ViewDetailLevel.Fine;
            view.DisplayStyle = DisplayStyle.ShadingWithEdges;

            // Lines keep their thickness on paper, so make the piece some 300 mm there.
            double size = new FilteredElementCollector(family).OfClass(typeof(GenericForm)).Select(f => f.get_BoundingBox(null))
                .Where(b => b != null).Select(b => b.Min.DistanceTo(b.Max)).DefaultIfEmpty(1).Max();
            view.Scale = Math.Min(Math.Max((int)Math.Round(UnitConversion.ToMillimeters(size) / 300), 1), 1000);
            return view;
        }

        protected static string CheckName(string name, string what)
        {
            string trimmed = (name ?? "").Trim();
            return trimmed.Length > 0 && ExportFolder.SafeName(trimmed) == trimmed
                ? trimmed
                : throw new ArgumentException($"{what} '{name}' can't be a file name. Leave out characters such as / : * ? \" < > |.");
        }
    }
}
