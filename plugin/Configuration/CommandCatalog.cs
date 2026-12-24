using Newtonsoft.Json;
using revit_mcp_plugin.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace revit_mcp_plugin.Configuration
{
    /// <summary>
    /// Reads the command sets installed under Commands/ and stores which of their commands are enabled.
    /// </summary>
    public static class CommandCatalog
    {
        /// <summary>
        /// The installed command sets, with the enabled state of each command.
        /// </summary>
        public static List<CommandSet> Load()
        {
            var enabled = new HashSet<string>(
                ReadRegistry().Commands.Where(c => c.Enabled).Select(c => c.CommandName));
            var commandSets = new List<CommandSet>();

            foreach (string directory in Directory.GetDirectories(PathManager.GetCommandsDirectoryPath()))
            {
                string manifestPath = Path.Combine(directory, "command.json");
                if (Path.GetFileName(directory).StartsWith(".") || !File.Exists(manifestPath))
                    continue;

                var manifest = JsonConvert.DeserializeObject<CommandJson>(File.ReadAllText(manifestPath));
                if (manifest == null)
                    continue;

                // Each supported Revit version has its own folder, named after the year.
                List<string> versions = Directory.GetDirectories(directory)
                    .Select(Path.GetFileName)
                    .Where(name => int.TryParse(name, out _))
                    .ToList();

                var commandSet = new CommandSet { Name = manifest.Name, Description = manifest.Description };
                foreach (CommandItemJson item in manifest.Commands)
                {
                    CommandConfig command = CreateConfig(directory, versions, manifest, item);
                    if (command == null)
                        continue;

                    command.Enabled = enabled.Contains(command.CommandName);
                    commandSet.Commands.Add(command);
                }

                if (commandSet.Commands.Any())
                    commandSets.Add(commandSet);
            }

            return commandSets;
        }

        /// <summary>
        /// Stores the enabled commands. The others are left out of the registry, so they don't load.
        /// </summary>
        public static void Save(IEnumerable<CommandSet> commandSets)
        {
            var registry = new CommandRegistryJson
            {
                Commands = commandSets.SelectMany(set => set.Commands).Where(c => c.Enabled).ToList()
            };

            File.WriteAllText(
                PathManager.GetCommandRegistryFilePath(),
                JsonConvert.SerializeObject(registry, Formatting.Indented));
        }

        public static bool HasEnabledCommands()
        {
            try
            {
                return ReadRegistry().Commands.Any(c => c.Enabled);
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                // The settings window opens next and reports the problem.
                return false;
            }
        }

        private static CommandRegistryJson ReadRegistry()
        {
            string json = File.ReadAllText(PathManager.GetCommandRegistryFilePath());
            return JsonConvert.DeserializeObject<CommandRegistryJson>(json) ?? new CommandRegistryJson();
        }

        /// <returns>Null when no installed Revit version has the command's assembly.</returns>
        private static CommandConfig CreateConfig(
            string directory, List<string> versions, CommandJson manifest, CommandItemJson item)
        {
            string assemblyName = null;
            var supported = new List<string>();

            foreach (string version in versions)
            {
                string versionDirectory = Path.Combine(directory, version);
                string candidate = string.IsNullOrEmpty(item.AssemblyPath)
                    ? Directory.GetFiles(versionDirectory, "*.dll").Select(Path.GetFileName).FirstOrDefault()
                    : item.AssemblyPath;

                if (candidate == null || !File.Exists(Path.Combine(versionDirectory, candidate)))
                    continue;

                assemblyName = assemblyName ?? candidate;
                supported.Add(version);
            }

            if (assemblyName == null)
                return null;

            return new CommandConfig
            {
                CommandName = item.CommandName,
                Description = item.Description,
                // CommandManager replaces {VERSION} with the running Revit's year.
                AssemblyPath = Path.Combine(manifest.Name, "{VERSION}", assemblyName),
                SupportedRevitVersions = supported.ToArray(),
                Developer = manifest.Developer ?? new DeveloperInfo()
            };
        }
    }

    public class CommandSet
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public List<CommandConfig> Commands { get; set; } = new List<CommandConfig>();
    }

    public class CommandRegistryJson
    {
        public List<CommandConfig> Commands { get; set; } = new List<CommandConfig>();
    }

    public class CommandJson
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public List<CommandItemJson> Commands { get; set; } = new List<CommandItemJson>();
        public DeveloperInfo Developer { get; set; }
    }

    public class CommandItemJson
    {
        public string CommandName { get; set; }
        public string Description { get; set; }
        public string AssemblyPath { get; set; }
    }
}
