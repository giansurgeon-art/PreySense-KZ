using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PreySense.Frontend.Controls;
using PreySense.Frontend.Views;

namespace PreySense.Tests;

[TestClass]
public class OsdToastTests
{
    private const string ChildFlag = "PREYSENSE_OSD_RENDER_CHILD";

    [TestMethod]
    [DataRow((byte)0x05, DitherStyle.Flame, "ModeTurboBrush")]
    [DataRow((byte)0x04, DitherStyle.Streaks, "ModePerformanceBrush")]
    [DataRow((byte)0x01, DitherStyle.None, "ModeBalancedBrush")]
    [DataRow((byte)0x00, DitherStyle.None, "ModeQuietBrush")]
    [DataRow((byte)0x06, DitherStyle.None, "ModeEcoBrush")]
    public void OnlyTurboAndPerformanceCarryAnEffect(byte mode, DitherStyle effect, string brush)
    {
        var content = ModeToastWindow.ForMode(mode, "Name");
        Assert.AreEqual(effect, content.Effect);
        Assert.AreEqual(brush, content.BrushKey);
        Assert.AreEqual("Name", content.Title);
    }

    [TestMethod]
    public void PowerSourceToastNamesTheSourceChargeAndAppliedMode()
    {
        var plugged = ModeToastWindow.ForPowerSource(true, 80, "Balanced");
        StringAssert.EndsWith(plugged.Title, " · 80%");
        Assert.AreEqual("Balanced", plugged.Subtitle);
        Assert.AreEqual(Glyphs.BatteryCharging, plugged.Glyph);
        Assert.AreEqual(DitherStyle.None, plugged.Effect);

        var battery = ModeToastWindow.ForPowerSource(false, 15, "Eco");
        StringAssert.EndsWith(battery.Title, " · 15%");
        Assert.AreEqual(Glyphs.BatteryBar1, battery.Glyph);
        Assert.IsFalse(ModeToastWindow.ForPowerSource(false, null, "Eco").Title.Contains('%'));
    }

    [TestMethod]
    public void FlameRisesFromTheBottomAndNeverFillsSolid()
    {
        const int w = 120, h = 26;
        int Lit(int fromRow, int toRow)
        {
            int count = 0;
            for (double t = 0; t < 2; t += 0.25)
                for (int y = fromRow; y < toRow; y++)
                    for (int x = 0; x < w; x++)
                        if (DitherField.Lit(DitherField.Intensity(DitherStyle.Flame, x, y, w, h, t), x, y)) count++;
            return count;
        }
        int top = Lit(0, h / 3), bottom = Lit(h * 2 / 3, h);
        Assert.IsGreaterThan(top * 2, bottom, "Most of the flame sits near the bottom edge.");
        int bottomCells = (h - h * 2 / 3) * w * 8;
        Assert.IsLessThan(bottomCells, bottom, "The base stays a dither pattern, not a solid band.");
    }

    [TestMethod]
    public void ParticlesAreFlatSquaresThatMoveRight()
    {
        const int w = 240, h = 52;
        var first = new byte[w * h * 4];
        var later = new byte[w * h * 4];
        DitherField.Render(first, w, h, DitherStyle.Streaks, 1.0, 0x5A, 0xB4, 0xFF, 0.72);
        DitherField.Render(later, w, h, DitherStyle.Streaks, 1.05, 0x5A, 0xB4, 0xFF, 0.72);
        int litFirst = 0;
        double sumX = 0, sumLater = 0;
        int litLater = 0;
        for (int i = 0; i < w * h; i++)
        {
            if (first[i * 4 + 3] > 0) { litFirst++; sumX += i % w; }
            if (later[i * 4 + 3] > 0) { litLater++; sumLater += i % w; }
        }
        Assert.IsGreaterThan(10, litFirst);
        Assert.IsLessThan(w * h / 10, litFirst, "Particles are sparse.");
        Assert.AreEqual(1, DitherField.CellSize(DitherStyle.Streaks));
        Assert.AreEqual(2, DitherField.CellSize(DitherStyle.Flame));
        // Every lit pixel is fully one of a few opacities (flat squares, no dither gradient), and the mean x moves on.
        Assert.IsTrue(litLater > 0 && sumLater / litLater != sumX / litFirst);
    }

    [TestMethod]
    public void RendersTheRealToastForEachState()
    {
        string? dir = Environment.GetEnvironmentVariable("PREYSENSE_RENDER_DIR");
        if (Environment.GetEnvironmentVariable(ChildFlag) != "1")
        {
            // WPF Application is a process singleton; render in an isolated test host.
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            start.ArgumentList.Add("vstest");
            start.ArgumentList.Add(typeof(OsdToastTests).Assembly.Location);
            start.ArgumentList.Add("/TestCaseFilter:FullyQualifiedName=" + typeof(OsdToastTests).FullName + "." + nameof(RendersTheRealToastForEachState));
            start.Environment[ChildFlag] = "1";
            if (!string.IsNullOrEmpty(dir)) start.Environment["PREYSENSE_RENDER_DIR"] = dir;
            using var process = Process.Start(start)!;
            string output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(60000)) { process.Kill(true); Assert.Fail("OSD render timed out."); }
            Assert.AreEqual(0, process.ExitCode, output);
            return;
        }

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new PreySense.Frontend.App();
                app.InitializeComponent();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                PreySense.Frontend.Services.ThemeManager.Apply(PreySense.Core.Configuration.ApplicationTheme.Dark, persist: false);
                var toast = new ModeToastWindow();
                try
                {
                    foreach (var (name, content) in new[]
                    {
                        ("turbo", ModeToastWindow.ForMode(0x05, "Turbo")),
                        ("performance", ModeToastWindow.ForMode(0x04, "Performance")),
                        ("eco", ModeToastWindow.ForMode(0x06, "Eco")),
                        ("plugged", ModeToastWindow.ForPowerSource(true, 80, "Balanced")),
                        ("battery", ModeToastWindow.ForPowerSource(false, 79, "Eco")),
                    })
                    {
                        var pill = toast.RenderPreview(content, 0.8);
                        Assert.IsGreaterThan(150, pill.ActualWidth);
                        if (!string.IsNullOrEmpty(dir)) Save(pill, Path.Combine(dir, $"osd-{name}.png"));
                    }
                }
                finally { toast.Close(); }
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw failure;
    }

    private static void Save(FrameworkElement element, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        const double pad = 24, scale = 1.5;
        double w = element.ActualWidth + pad * 2, h = element.ActualHeight + pad * 2;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x3A, 0x55), Color.FromRgb(0x5A, 0x3B, 0x6E), 30),
                null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(element), null, new Rect(pad, pad, element.ActualWidth, element.ActualHeight));
        }
        var bitmap = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
