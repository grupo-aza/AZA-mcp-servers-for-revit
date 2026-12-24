using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using revit_mcp_plugin.UI;

namespace revit_mcp_plugin.Core
{
    [Transaction(TransactionMode.Manual)]
    public class Settings : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            if (!ShowWindow())
            {
                return Result.Cancelled;
            }

            // Commands are loaded when the service starts, so a running one restarts to pick up the change.
            if (ConnectionService.Instance.IsRunning)
            {
                ConnectionService.Instance.Stop();
                MCPServiceConnection.Connect(commandData.Application);
            }

            return Result.Succeeded;
        }

        /// <summary>
        /// Modal, so that saving can apply the change while Revit is still running this command.
        /// </summary>
        /// <returns>True when the user saved.</returns>
        internal static bool ShowWindow()
        {
            var window = new SettingsWindow(ConnectionService.Instance.IsRunning);
            _ = new System.Windows.Interop.WindowInteropHelper(window)
            {
                Owner = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle
            };

            return window.ShowDialog() == true;
        }
    }
}
