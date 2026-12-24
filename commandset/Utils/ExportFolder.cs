using System.IO;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>
    /// Collects exported files in a temporary folder and moves them to their destination only when all are done,
    /// so a failed export leaves nothing half made and no file is replaced unless that was asked for.
    /// </summary>
    /// <remarks>Has no Revit dependencies so it can be tested outside Revit.</remarks>
    public sealed class ExportFolder : IDisposable
    {
        private const int MaxNameLength = 120;

        private readonly bool _overwrite;

        /// <param name="target">Full path. Created if it doesn't exist.</param>
        public ExportFolder(string target, bool overwrite)
        {
            if (!Path.IsPathRooted(target))
            {
                throw new ArgumentException($"'{target}' is not a full path, such as C:\\Projetos\\Casa\\PDF.");
            }

            Target = Path.GetFullPath(target);
            _overwrite = overwrite;
            Work = Path.Combine(Path.GetTempPath(), $"AZAMCP-export-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Work);
        }

        public string Target { get; }

        /// <summary>Where to export to.</summary>
        public string Work { get; }

        /// <summary>Makes text safe as a file name, without the extension.</summary>
        public static string SafeName(string text)
        {
            char[] invalid = Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToArray();
            string name = new string((text ?? "").Select(c => invalid.Contains(c) || char.IsControl(c) ? '-' : c).ToArray()).Trim(' ', '.');
            if (name.Length > MaxNameLength)
            {
                name = name.Substring(0, MaxNameLength).Trim(' ', '.');
            }

            return name.Length > 0 ? name : "sem nome";
        }

        /// <summary>Safe names, numbered where two would be the same.</summary>
        public static List<string> UniqueNames(IEnumerable<string> texts)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new List<string>();
            foreach (string text in texts)
            {
                string safe = SafeName(text);
                string name = safe;
                for (int i = 2; !used.Add(name); i++)
                {
                    name = $"{safe} ({i})";
                }

                names.Add(name);
            }

            return names;
        }

        /// <summary>Throws if any of these files exists and may not be replaced. Call it before a long export.</summary>
        public void CheckFree(IEnumerable<string> fileNames)
        {
            List<string> taken = _overwrite
                ? new List<string>()
                : fileNames.Where(name => File.Exists(Path.Combine(Target, name))).ToList();
            if (taken.Count > 0)
            {
                throw new InvalidOperationException(
                    $"These files already exist in {Target}, so nothing was exported: {string.Join(", ", taken.Take(20))}" +
                    $"{(taken.Count > 20 ? $" and {taken.Count - 20} more" : "")}. Use overwrite only if the user agrees, or another folder.");
            }
        }

        /// <summary>Moves what was exported to its destination and returns the full paths.</summary>
        public List<string> Publish()
        {
            List<string> files = Directory.GetFiles(Work).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (files.Count == 0)
            {
                throw new InvalidOperationException("Revit finished the export without creating any file.");
            }

            CheckFree(files.Select(Path.GetFileName));
            Directory.CreateDirectory(Target);
            var published = new List<string>();
            foreach (string file in files)
            {
                string destination = Path.Combine(Target, Path.GetFileName(file));
                File.Copy(file, destination, _overwrite);
                published.Add(destination);
            }

            return published;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Work, true);
            }
            catch (IOException)
            {
                // Something, such as an antivirus, still has a file open. It's the temp folder, so Windows cleans it up.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
