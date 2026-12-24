using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace revit_mcp_plugin.UI
{
    /// <summary>
    /// Ribbon icons, drawn as in AZA Hidráulico: 2px outline on a 32px grid, in the ink of Revit's theme.
    /// </summary>
    internal static class RibbonIcons
    {
        // The two halves of a connector: apart when disconnected, joined when connected.
        public const string Disconnected =
            "M2,16 H6 M13,8 V24 C8,24 6,20 6,16 C6,12 8,8 13,8 Z " +
            "M21,8 V24 C26,24 28,20 28,16 C28,12 26,8 21,8 Z M28,16 H31 M21,13 H17 M21,19 H17";
        public const string Connected =
            "M2,16 H7 M16,8 V24 M16,8 C10,8 7,11 7,16 C7,21 10,24 16,24 C22,24 25,21 25,16 C25,11 22,8 16,8 Z M25,16 H30";
        public const string Settings =
            "M3,8 H15 M21,8 H29 M15,8 A3,3 0 1 0 21,8 A3,3 0 1 0 15,8 " +
            "M3,16 H8 M14,16 H29 M8,16 A3,3 0 1 0 14,16 A3,3 0 1 0 8,16 " +
            "M3,24 H18 M24,24 H29 M18,24 A3,3 0 1 0 24,24 A3,3 0 1 0 18,24";

        public static ImageSource Draw(string shape, int size, bool dark)
        {
            var ink = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? "#EDEDED" : "#171717"));
            var pen = new Pen(ink, 2)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };

            var visual = new DrawingVisual();
            using (DrawingContext context = visual.RenderOpen())
            {
                context.PushTransform(new ScaleTransform(size / 32d, size / 32d));
                context.DrawGeometry(null, pen, Geometry.Parse(shape));
                context.Pop();
            }

            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
