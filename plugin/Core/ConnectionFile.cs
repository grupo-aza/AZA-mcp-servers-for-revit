using System;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;

namespace revit_mcp_plugin.Core
{
    /// <summary>
    /// Tells the MCP server how to reach this Revit: the pipe, and the token it must send with each request.
    /// Each running Revit has its own file, named after its process. They sit in the current user's %LOCALAPPDATA%,
    /// so other users on a shared machine can't read them.
    /// </summary>
    public static class ConnectionFile
    {
        private static readonly int ProcessId = Process.GetCurrentProcess().Id;

        public static string Folder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AZAMCP",
            "connections");

        private static string FilePath => Path.Combine(Folder, ProcessId + ".json");

        public static void Write(string revitVersion, string pipe, string token)
        {
            Directory.CreateDirectory(Folder);
            DeleteLeftovers();
            File.WriteAllText(FilePath, JsonConvert.SerializeObject(new { pid = ProcessId, revitVersion, pipe, token }));
        }

        public static void Delete() => TryDelete(FilePath);

        /// <summary>A Revit that crashed leaves its file behind.</summary>
        private static void DeleteLeftovers()
        {
            foreach (string file in Directory.GetFiles(Folder, "*.json"))
            {
                if (!int.TryParse(Path.GetFileNameWithoutExtension(file), out int id) || !IsRunning(id))
                {
                    TryDelete(file);
                }
            }
        }

        private static bool IsRunning(int processId)
        {
            try
            {
                using (Process.GetProcessById(processId))
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static void TryDelete(string file)
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
