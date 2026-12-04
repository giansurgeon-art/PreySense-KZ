using System.IO;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PreySense.Core.Services;
using PreySense.Frontend.Services;

namespace PreySense.Tests;

[TestClass]
public class TrayTemperatureIconTests
{
    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception ex) { failure = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw failure;
    }

    [TestMethod]
    [DataRow(57, "57")]
    [DataRow(103, "103")]
    [DataRow(null, "--")]
    [DataRow(0, "--")]
    [DataRow(-1, "--")]
    public void FormatShowsTheReadingOrDashes(int? celsius, string expected) =>
        Assert.AreEqual(expected, TrayTemperatureIcon.Format(celsius));

    [TestMethod]
    public void DigitsFollowTheTaskbarThemeUntilWarmThenTurnAmberAndRed()
    {
        Assert.AreEqual(Colors.White, TrayTemperatureIcon.DigitColor(55, lightTaskbar: false));
        Assert.AreNotEqual(Colors.White, TrayTemperatureIcon.DigitColor(55, lightTaskbar: true));
        var warm = TrayTemperatureIcon.DigitColor(TrayTemperatureIcon.WarmCelsius, false);
        var hot = TrayTemperatureIcon.DigitColor(TrayTemperatureIcon.HotCelsius, false);
        Assert.AreNotEqual(Colors.White, warm);
        Assert.AreNotEqual(warm, hot);
        Assert.AreEqual(hot, TrayTemperatureIcon.DigitColor(99, true));
    }

    [TestMethod]
    [DataRow(16)]
    [DataRow(24)]
    [DataRow(32)]
    public void RendersOpaqueDigitsAndTheColoredBarWithinTheIcon(int size)
    {
        OnSta(() =>
        {
            var pixels = TrayTemperatureIcon.RenderPixels(TrayTemperatureSource.Cpu, 57, size, lightTaskbar: false);
            Assert.HasCount(size * size * 4, pixels);
            int bottomRow = (size - 1) * size * 4;
            Assert.AreEqual(255, pixels[bottomRow + 3], "The source bar fills the bottom row.");
            int inkAboveBar = 0;
            for (int y = 0; y < size - 3; y++)
                for (int x = 0; x < size; x++)
                    if (pixels[(y * size + x) * 4 + 3] > 128) inkAboveBar++;
            Assert.IsGreaterThan(size, inkAboveBar, "Digits are drawn above the bar.");
            Save(pixels, size, $"tray-cpu-57-{size}.png");
        });
    }

    [TestMethod]
    public void CreatesAndReleasesAnIconHandle()
    {
        OnSta(() =>
        {
            var pixels = TrayTemperatureIcon.RenderPixels(TrayTemperatureSource.Gpu, 88, 32, lightTaskbar: true);
            IntPtr icon = TrayTemperatureIcon.CreateIcon(pixels, 32);
            Assert.AreNotEqual(IntPtr.Zero, icon);
            Assert.IsTrue(DestroyIcon(icon));
            Save(pixels, 32, "tray-gpu-88-light-32.png");
            Save(TrayTemperatureIcon.RenderPixels(TrayTemperatureSource.Gpu, 73, 24, false), 24, "tray-gpu-73-24.png");
            Save(TrayTemperatureIcon.RenderPixels(TrayTemperatureSource.Cpu, 101, 24, false), 24, "tray-cpu-101-24.png");
            Save(TrayTemperatureIcon.RenderPixels(TrayTemperatureSource.Cpu, null, 24, false), 24, "tray-cpu-none-24.png");
        });
    }

    [TestMethod]
    public void TooltipNamesTheComponentAndReading()
    {
        Assert.AreEqual("CPU 57 °C · PreySense", TrayIconManager.Tooltip(TrayTemperatureSource.Cpu, 57));
        Assert.AreEqual("GPU — · PreySense", TrayIconManager.Tooltip(TrayTemperatureSource.Gpu, null));
    }

    [TestMethod]
    [DoNotParallelize]
    public void TrayIconsDemandOnlyTemperatures()
    {
        bool uiDemandBefore = TelemetryCoordinator.HasUiDemand;
        TelemetryCoordinator.SetDemand(TelemetryDemand.TrayIcons, true);
        try
        {
            Assert.AreEqual(TelemetryMetrics.Temperatures, TelemetryCoordinator.RequestedMetrics & TelemetryMetrics.Temperatures);
            Assert.AreEqual(uiDemandBefore, TelemetryCoordinator.HasUiDemand, "Tray icons must not start full UI sampling.");
        }
        finally { TelemetryCoordinator.SetDemand(TelemetryDemand.TrayIcons, false); }
    }

    // Writes previews for visual review when PREYSENSE_RENDER_DIR is set.
    private static void Save(byte[] straightBgra, int size, string name)
    {
        string? dir = Environment.GetEnvironmentVariable("PREYSENSE_RENDER_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, straightBgra, size * 4);
        // Upscaled 8x on a taskbar-like background so the pixels are visible.
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            bool light = name.Contains("light", StringComparison.Ordinal);
            dc.DrawRectangle(new SolidColorBrush(light ? Color.FromRgb(0xEE, 0xEE, 0xEE) : Color.FromRgb(0x1F, 0x1F, 0x1F)),
                null, new System.Windows.Rect(0, 0, size * 8, size * 8));
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
            dc.DrawImage(bitmap, new System.Windows.Rect(0, 0, size * 8, size * 8));
        }
        var target = new RenderTargetBitmap(size * 8, size * 8, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var stream = File.Create(Path.Combine(dir, name));
        encoder.Save(stream);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
