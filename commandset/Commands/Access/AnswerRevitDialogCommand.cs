using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Commands.Access
{
    /// <summary>Presses a button of the dialog that blocks Revit. Like get_revit_status, never waits for Revit's thread.</summary>
    public class AnswerRevitDialogCommand : IRevitCommand
    {
        public string CommandName => "answer_revit_dialog";

        public AnswerRevitDialogCommand(UIApplication uiApp)
        {
            RevitDialogs.Attach(uiApp);
        }

        public object Execute(JObject parameters, string requestId)
        {
            string title = parameters?["title"]?.Value<string>() ?? throw new ArgumentException("title is required.");
            string button = parameters["button"]?.Value<string>() ?? throw new ArgumentException("button is required.");

            RevitDialogs.OpenDialog dialog = RevitDialogs.FindOpen();
            if (dialog == null || dialog.Handle == IntPtr.Zero)
            {
                throw new InvalidOperationException(dialog == null
                    ? "No dialog is blocking Revit any more, so there is nothing to answer."
                    : "Revit is blocked, but the window couldn't be identified. The user has to answer it.");
            }

            // Another dialog may have replaced the one the AI read.
            if (!string.Equals((dialog.Title ?? "").Trim(), title.Trim(), StringComparison.CurrentCultureIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"The open dialog is now '{dialog.Title}', not '{title}'. Nothing was pressed. Call get_revit_status to read it.");
            }

            bool closed = DialogReader.Press(dialog, button);
            RevitDialogs.OpenDialog next = RevitDialogs.FindOpen();
            return new
            {
                success = true,
                closed,
                message = next == null
                    ? $"'{button}' was pressed and no dialog is blocking Revit now."
                    : $"'{button}' was pressed, but Revit is still blocked by {next}. Call get_revit_status to read it."
            };
        }
    }
}
