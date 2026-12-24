using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Commands.Access
{
    /// <summary>
    /// Says why Revit isn't answering. It never waits for Revit's thread, which is the thing that may be stuck.
    /// </summary>
    public class GetRevitStatusCommand : IRevitCommand
    {
        private readonly string _revitVersion;

        public string CommandName => "get_revit_status";

        public GetRevitStatusCommand(UIApplication uiApp)
        {
            _revitVersion = uiApp.Application.VersionNumber;
            RevitDialogs.Attach(uiApp);
        }

        public object Execute(JObject parameters, string requestId)
        {
            RevitDialogs.OpenDialog dialog = RevitDialogs.FindOpen();
            byte[] image = null;
            if (dialog != null && dialog.Handle != IntPtr.Zero)
            {
                DialogReader.ReadFully(dialog);
                image = DialogReader.Capture(dialog);
            }

            RevitDialogs.ShownMessage last = RevitDialogs.LastMessage;
            RevitCommandBase.RunningCommand running = RevitCommandBase.Running;

            return new
            {
                revitVersion = _revitVersion,
                window = RevitDialogs.MainWindowTitle,
                state = dialog != null ? "waiting_for_dialog" : running != null ? "running_command" : "ready_or_busy_with_user",
                message = dialog != null
                    ? $"Revit is blocked by {dialog}. Commands can't run until it is answered."
                    : running != null
                        ? $"Revit is running '{running.Name}'."
                        : "No dialog is open and no AZAMCP command is running. If commands still don't start, the user is probably in the middle of a Revit command or edit mode and needs to finish it.",
                openDialog = dialog == null ? null : new { title = dialog.Title, texts = dialog.Texts, buttons = dialog.Buttons },
                runningCommand = running == null ? null : new { name = running.Name, seconds = Math.Round((DateTime.Now - running.StartedAt).TotalSeconds) },
                lastMessageFromRevit = dialog == null || last == null ? null : new
                {
                    message = last.Message,
                    dialogId = last.DialogId,
                    secondsAgo = Math.Round((DateTime.Now - last.ShownAt).TotalSeconds)
                },
                image = image == null ? null : Convert.ToBase64String(image)
            };
        }
    }
}
