using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PreySense.Frontend.Services
{
    /// <summary>Which component a temperature tray icon shows.</summary>
    public enum TrayTemperatureSource { Cpu, Gpu }

    /// <summary>
    /// Draws a temperature tray icon: the reading in large digits (PreySense Mono) over a thin colored bar that tells CPU
    /// and GPU apart. Digits follow the taskbar's light/dark theme and turn amber, then red, as the component heats up.
    /// </summary>
    public static class TrayTemperatureIcon
    {
        public const int WarmCelsius = 70;
        public const int HotCelsius = 85;

        private static readonly Color CpuBar = Color.FromRgb(0x38, 0xBD, 0xF8);
        private static readonly Color GpuBar = Color.FromRgb(0x76, 0xB9, 0x00);
        private static readonly Color Warm = Color.FromRgb(0xFF, 0xB0, 0x20);
        private static readonly Color Hot = Color.FromRgb(0xFF, 0x4D, 0x4D);

        /// <summary>Text drawn for a reading: two or three digits, or "--" when unknown.</summary>
        public static string Format(int? celsius) =>
            celsius is int value and > 0 and < 200 ? value.ToString(CultureInfo.InvariantCulture) : "--";

        public static Color DigitColor(int? celsius, bool lightTaskbar) => celsius switch
        {
            >= HotCelsius => Hot,
            >= WarmCelsius => Warm,
            _ => lightTaskbar ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White
        };

        public static bool TaskbarUsesLightTheme()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
            }
            catch { return false; }
        }

        /// <summary>Renders the icon at <paramref name="size"/> pixels as straight-alpha BGRA rows (top-down).</summary>
        public static byte[] RenderPixels(TrayTemperatureSource source, int? celsius, int size, bool lightTaskbar)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                double bar = Math.Max(2, Math.Round(size / 8.0));
                dc.DrawRectangle(new SolidColorBrush(source == TrayTemperatureSource.Cpu ? CpuBar : GpuBar), null,
                    new Rect(0, size - bar, size, bar));

                string text = Format(celsius);
                var family = Application.Current?.TryFindResource("MonoFontFamily") as FontFamily ?? new FontFamily("Consolas");
                var typeface = new Typeface(family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                var brush = new SolidColorBrush(DigitColor(celsius, lightTaskbar));
                double available = size - bar - 1;
                // Size the font on "88" (or "888") so every reading, and the dashes, share one scale, leaving a
                // pixel of margin on each side; then center the ink of the actual text.
                string reference = new('8', Math.Max(2, text.Length));
                double em = available * 1.6;
                for (; em > 4; em -= 0.25)
                {
                    var bounds = new FormattedText(reference, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        typeface, em, brush, 1.0).BuildGeometry(new Point(0, 0)).Bounds;
                    if (bounds.Width <= size - 2 && bounds.Height <= available) break;
                }
                var glyphs = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    typeface, em, brush, 1.0).BuildGeometry(new Point(0, 0));
                var ink = glyphs.Bounds;
                if (!ink.IsEmpty)
                {
                    glyphs.Transform = new TranslateTransform(
                        Math.Round((size - ink.Width) / 2 - ink.X), Math.Round((available - ink.Height) / 2 - ink.Y));
                    dc.DrawGeometry(brush, null, glyphs);
                }
            }

            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var pixels = new byte[size * size * 4];
            bitmap.CopyPixels(pixels, size * 4, 0);
            // Icons use straight (not premultiplied) alpha.
            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte alpha = pixels[i + 3];
                if (alpha is 0 or 255) continue;
                pixels[i] = (byte)Math.Min(255, pixels[i] * 255 / alpha);
                pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] * 255 / alpha);
                pixels[i + 2] = (byte)Math.Min(255, pixels[i + 2] * 255 / alpha);
            }
            return pixels;
        }

        /// <summary>Creates an HICON from straight-alpha BGRA rows. The caller destroys it with DestroyIcon.</summary>
        public static IntPtr CreateIcon(byte[] pixels, int size)
        {
            var header = new BITMAPV5HEADER
            {
                bV5Size = (uint)Marshal.SizeOf<BITMAPV5HEADER>(),
                bV5Width = size,
                bV5Height = -size,
                bV5Planes = 1,
                bV5BitCount = 32,
                bV5Compression = 3, // BI_BITFIELDS
                bV5RedMask = 0x00FF0000,
                bV5GreenMask = 0x0000FF00,
                bV5BlueMask = 0x000000FF,
                bV5AlphaMask = 0xFF000000
            };
            IntPtr color = CreateDIBSection(IntPtr.Zero, ref header, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (color == IntPtr.Zero) return IntPtr.Zero;
            IntPtr mask = CreateBitmap(size, size, 1, 1, IntPtr.Zero);
            try
            {
                Marshal.Copy(pixels, 0, bits, Math.Min(pixels.Length, size * size * 4));
                var info = new ICONINFO { fIcon = true, hbmColor = color, hbmMask = mask };
                return CreateIconIndirect(ref info);
            }
            finally
            {
                DeleteObject(color);
                if (mask != IntPtr.Zero) DeleteObject(mask);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ICONINFO
        {
            [MarshalAs(UnmanagedType.Bool)] public bool fIcon;
            public int xHotspot, yHotspot;
            public IntPtr hbmMask, hbmColor;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPV5HEADER
        {
            public uint bV5Size;
            public int bV5Width, bV5Height;
            public ushort bV5Planes, bV5BitCount;
            public uint bV5Compression, bV5SizeImage;
            public int bV5XPelsPerMeter, bV5YPelsPerMeter;
            public uint bV5ClrUsed, bV5ClrImportant;
            public uint bV5RedMask, bV5GreenMask, bV5BlueMask, bV5AlphaMask, bV5CSType;
            public int endpoints0, endpoints1, endpoints2, endpoints3, endpoints4, endpoints5, endpoints6, endpoints7, endpoints8;
            public uint bV5GammaRed, bV5GammaGreen, bV5GammaBlue, bV5Intent, bV5ProfileData, bV5ProfileSize, bV5Reserved;
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPV5HEADER header, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitCount, IntPtr bits);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);
        [DllImport("user32.dll")]
        private static extern IntPtr CreateIconIndirect(ref ICONINFO info);
    }
}
