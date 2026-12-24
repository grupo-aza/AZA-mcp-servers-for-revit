using System.IO;
using Autodesk.Revit.ApplicationServices;

namespace RevitMCPCommandSet.Services.Families
{
    /// <summary>The templates (.rft) installed with Revit. Their names are in the language of the installation.</summary>
    internal static class FamilyTemplates
    {
        public static string Folder(Application app)
        {
            string folder = app.FamilyTemplatePath;
            return !string.IsNullOrEmpty(folder) && Directory.Exists(folder)
                ? folder
                : throw new InvalidOperationException(
                    "Revit has no folder of family templates set. Ask the user to install the Autodesk content or to set it in File > Options > File Locations.");
        }

        /// <summary>Paths without the extension, relative to the folder, such as "Anotações\Símbolo genérico".</summary>
        public static List<string> Names(Application app)
        {
            string folder = Folder(app).TrimEnd('\\', '/');
            return Directory.GetFiles(folder, "*.rft", SearchOption.AllDirectories)
                .Select(f => f.Substring(folder.Length + 1))
                .Select(f => f.Substring(0, f.Length - 4))
                .OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public static string Find(Application app, string name)
        {
            string wanted = (name ?? "").Trim();
            if (wanted.EndsWith(".rft", StringComparison.OrdinalIgnoreCase))
            {
                if (Path.IsPathRooted(wanted) && File.Exists(wanted))
                {
                    return wanted;
                }

                wanted = wanted.Substring(0, wanted.Length - 4);
            }

            List<string> names = Names(app);
            List<string> matches = names
                .Where(n => string.Equals(n, wanted, StringComparison.CurrentCultureIgnoreCase)
                    || string.Equals(Path.GetFileName(n), wanted, StringComparison.CurrentCultureIgnoreCase))
                .ToList();
            return matches.Count == 1
                ? Path.Combine(Folder(app), matches[0] + ".rft")
                : throw new ArgumentException(
                    $"There {(matches.Count > 1 ? "are several templates" : "is no template")} '{name}'. Use one of the names from list_family_templates.");
        }
    }
}
