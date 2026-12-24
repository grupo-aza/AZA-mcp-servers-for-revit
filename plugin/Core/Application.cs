using Autodesk.Revit.UI;
using revit_mcp_plugin.UI;
using System.Reflection;

namespace revit_mcp_plugin.Core
{
    public class Application : IExternalApplication
    {
        private static PushButton _connectionButton;
        private static PushButton _settingsButton;

        public Result OnStartup(UIControlledApplication application)
        {
            string assemblyPath = Assembly.GetExecutingAssembly().Location;

            // Without a tab name, Revit puts the panel in its own Add-Ins (Complementos) tab.
            RibbonPanel panel = application.CreateRibbonPanel("AZAMCP");

            _connectionButton = (PushButton)panel.AddItem(new PushButtonData(
                "ID_EXCMD_TOGGLE_REVIT_MCP", "Conectar", assemblyPath, typeof(MCPServiceConnection).FullName));

            _settingsButton = (PushButton)panel.AddItem(new PushButtonData(
                "ID_EXCMD_MCP_SETTINGS", "Configurações", assemblyPath, typeof(Settings).FullName));
            _settingsButton.ToolTip = "Escolhe os comandos que a IA pode usar neste Revit.";

            RefreshRibbon();

#if REVIT2024_OR_GREATER
            application.ThemeChanged += (sender, args) => RefreshRibbon();
#endif

            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            try
            {
                if (SocketService.Instance.IsRunning)
                {
                    SocketService.Instance.Stop();
                }
            }
            catch { }

            return Result.Succeeded;
        }

        /// <summary>
        /// Shows the connection state and the current Revit theme on the ribbon buttons.
        /// </summary>
        public static void RefreshRibbon()
        {
            if (_connectionButton == null || _settingsButton == null) return;

            bool connected = SocketService.Instance.IsRunning;
            string icon = connected ? "connected" : "connect";

            _connectionButton.ItemText = connected ? "Desconectar" : "Conectar";
            _connectionButton.ToolTip = connected
                ? "A IA está conectada a este Revit. Clique para desconectar."
                : "Permite que a IA deste computador leia e altere o modelo aberto.";
            _connectionButton.LargeImage = AzaTheme.RibbonIcon(icon, 32);
            _connectionButton.Image = AzaTheme.RibbonIcon(icon, 16);

            _settingsButton.LargeImage = AzaTheme.RibbonIcon("settings", 32);
            _settingsButton.Image = AzaTheme.RibbonIcon("settings", 16);
        }
    }
}
