using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>
    /// Reads and answers the window that blocks Revit, so the AI doesn't need control of the user's screen.
    /// Uses Windows' accessibility interface, which also sees the text and buttons that task dialogs draw themselves.
    /// Call it from a connection thread, never from Revit's.
    /// </summary>
    public static class DialogReader
    {
        private const int MaxItems = 40;
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);

        /// <summary>Replaces the texts and buttons with everything the window shows, when Windows can tell.</summary>
        public static void ReadFully(RevitDialogs.OpenDialog dialog)
        {
            List<string> texts = null;
            List<string> buttons = null;
            RunWithPatience(() =>
            {
                AutomationElement window = AutomationElement.FromHandle(dialog.Handle);
                List<string> foundTexts = Names(window, ControlType.Text);
                List<string> foundButtons = Buttons(window).Select(b => b.Current.Name).Distinct().Take(MaxItems).ToList();
                texts = foundTexts;
                buttons = foundButtons;
            });

            if (texts?.Count > 0)
            {
                dialog.Texts = texts;
            }

            if (buttons?.Count > 0)
            {
                dialog.Buttons = buttons;
            }
        }

        /// <summary>Presses a button and waits for the window to go away. Returns false if it stayed open.</summary>
        public static bool Press(RevitDialogs.OpenDialog dialog, string button)
        {
            AutomationElement target = null;
            var available = new List<string>();
            RunWithPatience(() =>
            {
                List<AutomationElement> buttons = Buttons(AutomationElement.FromHandle(dialog.Handle));
                available = buttons.Select(b => b.Current.Name).ToList();
                target = buttons.FirstOrDefault(b => Same(b.Current.Name, button));
            });
            if (target == null)
            {
                throw new ArgumentException(available.Count > 0
                    ? $"The dialog has no button '{button}' that can be pressed. It has: {string.Join(", ", available)}."
                    : "Windows couldn't list this dialog's buttons, so the user has to answer it.");
            }

            // Pressing can take as long as what the button does, so only the window's fate is waited for.
            RunWithPatience(() => ((InvokePattern)target.GetCurrentPattern(InvokePattern.Pattern)).Invoke());
            DateTime limit = DateTime.UtcNow + Patience;
            while (IsWindowVisible(dialog.Handle))
            {
                if (DateTime.UtcNow > limit)
                {
                    return false;
                }

                Thread.Sleep(100);
            }

            return true;
        }

        /// <summary>A PNG of the window, even if others cover it. Null when Windows can't draw it.</summary>
        public static byte[] Capture(RevitDialogs.OpenDialog dialog)
        {
            byte[] image = null;
            RunWithPatience(() => image = CaptureNow(dialog.Handle));
            return image;
        }

        private static byte[] CaptureNow(IntPtr window)
        {
            if (!GetWindowRect(window, out Rect area) || area.Right <= area.Left || area.Bottom <= area.Top)
            {
                return null;
            }

            IntPtr screen = GetDC(IntPtr.Zero);
            IntPtr canvas = CreateCompatibleDC(screen);
            IntPtr bitmap = CreateCompatibleBitmap(screen, area.Right - area.Left, area.Bottom - area.Top);
            IntPtr previous = SelectObject(canvas, bitmap);
            try
            {
                if (!PrintWindow(window, canvas, PwRenderFullContent))
                {
                    return null;
                }

                SelectObject(canvas, previous);
                BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
                    bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(source));
                using (var stream = new MemoryStream())
                {
                    encoder.Save(stream);
                    return stream.ToArray();
                }
            }
            finally
            {
                DeleteObject(bitmap);
                DeleteDC(canvas);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }

        private static List<string> Names(AutomationElement window, ControlType type) =>
            window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, type))
                .Cast<AutomationElement>()
                .Select(e => e.Current.Name)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct()
                .Take(MaxItems)
                .ToList();

        private static List<AutomationElement> Buttons(AutomationElement window) =>
            window.FindAll(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.IsEnabledProperty, true),
                    new PropertyCondition(AutomationElement.IsInvokePatternAvailableProperty, true)))
                .Cast<AutomationElement>()
                .Where(b => !string.IsNullOrWhiteSpace(b.Current.Name))
                .ToList();

        private static bool Same(string a, string b) =>
            string.Equals(Plain(a), Plain(b), StringComparison.CurrentCultureIgnoreCase);

        private static string Plain(string name) => (name ?? "").Replace("&", "").Trim();

        /// <summary>The window belongs to a thread that may not be answering, so no call to it may wait forever.</summary>
        private static void RunWithPatience(Action work)
        {
            Exception error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    work();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            })
            {
                IsBackground = true
            };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
            if (thread.Join(Patience) && error != null)
            {
                // The window may have closed meanwhile. Callers treat missing details as unknown.
                System.Diagnostics.Trace.WriteLine($"AZAMCP couldn't read Revit's dialog: {error.Message}");
            }
        }

        private const uint PwRenderFullContent = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect area);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr window, IntPtr canvas, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr window);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr window, IntPtr canvas);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr canvas);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr canvas, int width, int height);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr canvas, IntPtr item);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr item);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr canvas);
    }
}
