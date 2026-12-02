using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows;
using PreySense.Frontend.Views;

namespace PreySense.Tests;

/// <summary>
/// Shows every feature window against the real application resources so a missing or mistyped
/// shared style or resource key fails here instead of when the user opens the window.
/// MainWindow is excluded: its constructor creates the tray icon.
/// </summary>
[TestClass]
[DoNotParallelize]
public class AllWindowsLoadTests
{
    private const string ChildFlag = "PREYSENSE_ALL_WINDOWS_SMOKE_CHILD";

    [TestMethod]
    public void FeatureWindows_ApplyTemplatesWithSharedStyles()
    {
        // WPF Application is a process singleton; run in an isolated test host like the Settings smoke test.
        if (Environment.GetEnvironmentVariable(ChildFlag) != "1")
        {
            var start = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
                CreateNoWindow = true
            };
            start.ArgumentList.Add("vstest");
            start.ArgumentList.Add(typeof(AllWindowsLoadTests).Assembly.Location);
            start.ArgumentList.Add("/TestCaseFilter:FullyQualifiedName=" +
                typeof(AllWindowsLoadTests).FullName + "." + nameof(FeatureWindows_ApplyTemplatesWithSharedStyles));
            start.Environment[ChildFlag] = "1";
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(60000))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail("Isolated window smoke test timed out.");
            }
            Assert.AreEqual(0, process.ExitCode, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
            return;
        }

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var app = new PreySense.Frontend.App();
            try
            {
                app.InitializeComponent();
                Func<Window>[] factories =
                [
                    () => new SettingsWindow(), () => new ModeSettingsWindow(), () => new FanCurveWindow(),
                    () => new KeyboardWindow(), () => new MetricsWindow(), () => new OverlaySettingsWindow(),
                    () => new GamesWindow(), () => new TuningSettingsWindow(), () => new LightingSettingsWindow(),
                    () => new FanSettingsWindow(), () => new CustomModalDialog()
                ];
                foreach (var create in factories)
                {
                    Window? window = null;
                    try
                    {
                        window = create();
                        window.ShowActivated = false;
                        window.ShowInTaskbar = false;
                        window.Left = -20000;
                        window.Show();
                        window.UpdateLayout();
                    }
                    catch (Exception ex)
                    {
                        throw new AssertFailedException($"{window?.GetType().Name ?? "window"} failed to load: {ex}", ex);
                    }
                    finally { window?.Close(); }
                }
            }
            catch (Exception ex) { failure = ex; }
            finally { app.Shutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(50)), "Window smoke test hung.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
