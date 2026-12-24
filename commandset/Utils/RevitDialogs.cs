using System.Runtime.InteropServices;
using System.Text;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>
    /// Finds the dialog that is keeping Revit from running commands. Safe to call from any thread, and it only
    /// reads: it never clicks or closes anything.
    /// </summary>
    public static class RevitDialogs
    {
        public sealed class OpenDialog
        {
            /// <summary>Null when Revit is blocked but the window couldn't be identified.</summary>
            public string Title { get; set; }
            public List<string> Texts { get; set; } = new List<string>();
            public List<string> Buttons { get; set; } = new List<string>();
            internal IntPtr Handle { get; set; }

            public override string ToString()
            {
                if (Handle == IntPtr.Zero)
                {
                    return "a window that couldn't be identified";
                }

                string text = string.IsNullOrWhiteSpace(Title) ? "an untitled dialog" : $"the dialog '{Title}'";
                if (Texts.Count > 0)
                {
                    text += $", which says \"{string.Join(" ", Texts)}\"";
                }

                return Buttons.Count > 0 ? $"{text} (buttons: {string.Join(", ", Buttons)})" : text;
            }
        }

        public sealed class ShownMessage
        {
            public string DialogId { get; set; }
            public string Message { get; set; }
            public DateTime ShownAt { get; set; }
        }

        private static readonly object Sync = new object();
        private static bool _subscribed;
        private static IntPtr _mainWindow;
        private static volatile ShownMessage _lastMessage;

        /// <summary>
        /// The last message Revit announced. Its task dialogs draw their text themselves, so the window alone
        /// often shows only the title "Revit". It may belong to a dialog that has since closed.
        /// </summary>
        public static ShownMessage LastMessage => _lastMessage;

        /// <summary>Call on Revit's thread. Later calls only refresh the window handle.</summary>
        public static void Attach(UIApplication uiApp)
        {
            lock (Sync)
            {
                _mainWindow = uiApp.MainWindowHandle;
                if (_subscribed)
                {
                    return;
                }

                try
                {
                    uiApp.DialogBoxShowing += OnDialogBoxShowing;
                    _subscribed = true;
                }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
                {
                    // Only the message text is lost. Every command calls this while loading, so it must not throw.
                    System.Diagnostics.Trace.WriteLine($"AZAMCP can't follow Revit's dialogs: {ex.Message}");
                }
            }
        }

        /// <summary>Title of Revit's window, which names the open model and view.</summary>
        public static string MainWindowTitle => _mainWindow == IntPtr.Zero ? null : ReadText(_mainWindow);

        /// <summary>The dialog blocking Revit right now, or null when Revit's main window accepts input.</summary>
        public static OpenDialog FindOpen()
        {
            IntPtr main = _mainWindow;

            // Windows disables the owner while a modal dialog is open.
            if (main == IntPtr.Zero || !IsWindow(main) || IsWindowEnabled(main))
            {
                return null;
            }

            var candidates = new List<IntPtr>();
            EnumThreadWindows(GetWindowThreadProcessId(main, out _), (window, _) =>
            {
                if (window != main && IsWindowVisible(window) && IsWindowEnabled(window))
                {
                    candidates.Add(window);
                }

                return true;
            }, IntPtr.Zero);

            // Undocked views and palettes can stay enabled too, so prefer real dialogs, then windows Revit owns.
            IntPtr dialog = candidates
                .OrderByDescending(w => ClassName(w) == "#32770")
                .ThenByDescending(w => GetWindow(w, GwOwner) == main)
                .FirstOrDefault();
            if (dialog == IntPtr.Zero)
            {
                return new OpenDialog();
            }

            var open = new OpenDialog { Handle = dialog, Title = ReadText(dialog) };
            EnumChildWindows(dialog, (child, _) =>
            {
                if (!IsWindowVisible(child))
                {
                    return true;
                }

                string className = ClassName(child);
                List<string> target =
                    className == "Button" ? open.Buttons
                    : className == "Static" || className == "SysLink" ? open.Texts
                    : null;
                string text = target == null ? null : ReadText(child);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    target.Add(text.Replace("&", "").Trim());
                }

                return open.Texts.Count + open.Buttons.Count < 30;
            }, IntPtr.Zero);
            return open;
        }

        private static void OnDialogBoxShowing(object sender, DialogBoxShowingEventArgs e)
        {
            _lastMessage = new ShownMessage
            {
                DialogId = e.DialogId,
                Message = (e as TaskDialogShowingEventArgs)?.Message ?? (e as MessageBoxShowingEventArgs)?.Message,
                ShownAt = DateTime.Now
            };
        }

        /// <summary>Reads a window's text without hanging when Revit's thread isn't answering.</summary>
        private static string ReadText(IntPtr window)
        {
            var text = new StringBuilder(1024);
            IntPtr answered = SendMessageTimeout(
                window, WmGetText, new IntPtr(text.Capacity), text, SmtoAbortIfHung, 300, out _);
            return answered == IntPtr.Zero ? "" : text.ToString();
        }

        private static string ClassName(IntPtr window)
        {
            var name = new StringBuilder(256);
            GetClassName(window, name, name.Capacity);
            return name.ToString();
        }

        private const uint GwOwner = 4;
        private const uint WmGetText = 0x000D;
        private const uint SmtoAbortIfHung = 0x0002;

        private delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr window, uint relationship);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        private static extern bool EnumThreadWindows(uint threadId, EnumWindowsCallback callback, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsCallback callback, IntPtr parameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
        private static extern IntPtr SendMessageTimeout(
            IntPtr window, uint message, IntPtr wParam, StringBuilder lParam, uint flags, uint timeoutMilliseconds, out IntPtr result);
    }
}
