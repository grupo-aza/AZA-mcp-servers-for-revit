using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using revit_mcp_plugin.Configuration;
using System;
using System.Net.Sockets;

namespace revit_mcp_plugin.Core
{
    [Transaction(TransactionMode.Manual)]
    public class MCPServiceConnection : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            SocketService service = SocketService.Instance;

            if (service.IsRunning)
            {
                service.Stop();
                Application.RefreshRibbon();
                ShowMessage("Servidor parado", "A IA não tem mais acesso a este Revit.");
                return Result.Succeeded;
            }

            // A new installation has no command enabled, so the AI would connect and find nothing to use.
            if (!CommandCatalog.HasEnabledCommands() && !Settings.ShowWindow())
            {
                return Result.Cancelled;
            }

            if (!Connect(commandData.Application))
            {
                return Result.Cancelled;
            }

            // Revit only answers the AI after this dialog closes.
            ShowMessage(
                "Servidor iniciado",
                $"Comandos ativos: {service.CommandCount}. Clique em OK para a IA poder usar este Revit.");
            return Result.Succeeded;
        }

        private static void ShowMessage(string instruction, string content)
        {
            new TaskDialog("AZAMCP")
            {
                MainInstruction = instruction,
                MainContent = content,
                CommonButtons = TaskDialogCommonButtons.Ok
            }.Show();
        }

        /// <summary>
        /// Loads the enabled commands and starts listening. Must run inside a Revit command,
        /// because loading creates external events. The ribbon button shows the result.
        /// </summary>
        internal static bool Connect(UIApplication application)
        {
            SocketService service = SocketService.Instance;
            try
            {
                service.Initialize(application);
                service.Start();
                return true;
            }
            catch (Exception ex)
            {
                bool portInUse = ex is SocketException socketError &&
                    socketError.SocketErrorCode == SocketError.AddressAlreadyInUse;

                new TaskDialog("AZAMCP")
                {
                    MainInstruction = "Não foi possível conectar",
                    MainContent = portInUse
                        ? $"A porta {service.Port} já está em uso, provavelmente por outra janela do Revit com o AZAMCP conectado. Desconecte lá e tente de novo."
                        : "O serviço de conexão não iniciou. Veja os detalhes e tente de novo.",
                    ExpandedContent = ex.Message
                }.Show();
                return false;
            }
            finally
            {
                Application.RefreshRibbon();
            }
        }
    }
}
