using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace revit_mcp_plugin.UI
{
    /// <summary>
    /// AZA design system: color tokens for the light and dark themes, plus the styles in AzaTheme.xaml.
    /// Follows Revit's own theme, which exists from Revit 2024 on; older versions are always light.
    /// </summary>
    internal static class AzaTheme
    {
        private const string Component = "/RevitMCPPlugin;component/UI/";

        public static bool IsDark
        {
            get
            {
#if REVIT2024_OR_GREATER
                return Autodesk.Revit.UI.UIThemeManager.CurrentTheme == Autodesk.Revit.UI.UITheme.Dark;
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// Must run before the window's InitializeComponent, which looks the styles up.
        /// </summary>
        public static void Apply(Window window)
        {
            bool dark = IsDark;
            window.Resources.MergedDictionaries.Add(CreatePalette(dark));

            // Setting ResourceDictionary.Source to this address can leave the dictionary without the styles.
            window.Resources.MergedDictionaries.Add(
                (ResourceDictionary)Application.LoadComponent(new Uri(Component + "AzaTheme.xaml", UriKind.Relative)));

            window.SetResourceReference(Control.BackgroundProperty, "AzaBgAppBrush");
            window.SetResourceReference(Control.ForegroundProperty, "AzaTextBrush");
            window.SetResourceReference(Control.FontFamilyProperty, "AzaSans");
            window.FontSize = 14;
            window.UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);

            if (dark)
            {
                window.SourceInitialized += (sender, args) => UseDarkTitleBar(window);
            }
        }

        private static ResourceDictionary CreatePalette(bool dark)
        {
            var palette = new ResourceDictionary();

            void Token(string key, string darkColor, string lightColor)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? darkColor : lightColor));
                brush.Freeze();
                palette[key] = brush;
            }

            Token("AzaBgAppBrush", "#171717", "#F5F5F5");
            Token("AzaSurfaceBrush", "#1E1E1E", "#FFFFFF");
            Token("AzaFillSubtleBrush", "#333333", "#EBEBEB");
            Token("AzaBorderBrush", "#3D3D3D", "#E0E0E0");
            Token("AzaBorderSubtleBrush", "#2B2B2B", "#EDEDED");
            Token("AzaTextBrush", "#EDEDED", "#171717");
            Token("AzaTextSecondaryBrush", "#A3A3A3", "#5C5C5C");
            Token("AzaTextDisabledBrush", "#6B6B6B", "#A3A3A3");
            Token("AzaTextOnAccentBrush", "#171717", "#FFFFFF");
            Token("AzaAccentBrush", "#F5F5F5", "#171717");
            Token("AzaDangerBrush", "#FFFFFF", "#000000");

            // Button states: one and two steps from the resting gray.
            Token("AzaPrimaryBrush", "#EDEDED", "#171717");
            Token("AzaPrimaryHoverBrush", "#D4D4D4", "#2E2E2E");
            Token("AzaPrimaryPressedBrush", "#BDBDBD", "#404040");
            Token("AzaSecondaryHoverBrush", "#3D3D3D", "#E0E0E0");
            Token("AzaSecondaryPressedBrush", "#4A4A4A", "#D4D4D4");
            Token("AzaGhostHoverBrush", "#0FFFFFFF", "#0F171717");
            Token("AzaGhostPressedBrush", "#1AFFFFFF", "#1A171717");
            Token("AzaSwitchOffBrush", "#4A4A4A", "#D4D4D4");
            Token("AzaSwitchKnobBrush", "#EDEDED", "#FFFFFF");

            palette["AzaWordmark"] = LoadImage(dark ? "wordmark-white.png" : "wordmark-black.png");
            return palette;
        }

        private static ImageSource LoadImage(string file)
        {
            // A BitmapImage made straight from a relative address stays empty, so the file is read here.
            var address = new Uri(Component + "Assets/" + file, UriKind.Relative);
            using (Stream stream = Application.GetResourceStream(address).Stream)
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        private static void UseDarkTitleBar(Window window)
        {
            const int useImmersiveDarkMode = 20;
            int enabled = 1;

            // Older Windows versions return an error code and keep the system color.
            DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, useImmersiveDarkMode, ref enabled, sizeof(int));
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }
}
