using PreySense.Core.Services;
using PreySense.Frontend.Services;

namespace PreySense.Tests;

[TestClass]
public sealed class TrayTooltipTests
{
    [TestMethod]
    public void TooltipShowsUsageAndTemperaturePerDevice()
    {
        var snapshot = TelemetrySnapshot.Empty with { IsValid = true, CpuUsage = 38, CpuTemp = 71, GpuUsage = 92, GpuTemp = 68 };
        string text = TrayIconManager.FormatTooltip(snapshot);
        Assert.AreEqual("PreySense\nCPU  38% · 71°C\nGPU  92% · 68°C", text);
        Assert.IsLessThanOrEqualTo(127, text.Length, "Shell tooltips hold 127 characters.");
    }

    [TestMethod]
    public void TooltipMarksUnknownReadingsAndFallsBackToTheName()
    {
        var sleepingGpu = TelemetrySnapshot.Empty with { IsValid = true, CpuUsage = 5, CpuTemp = 48 };
        Assert.AreEqual("PreySense\nCPU  5% · 48°C\nGPU  — · —", TrayIconManager.FormatTooltip(sleepingGpu));
        Assert.AreEqual("PreySense", TrayIconManager.FormatTooltip(TelemetrySnapshot.Empty));
    }

    [TestMethod]
    public void TrayTooltipDemandRequestsUsageAndTemperatures()
    {
        TelemetryCoordinator.SetDemand(TelemetryDemand.TrayTooltip, true);
        try
        {
            var metrics = TelemetryCoordinator.RequestedMetrics;
            Assert.IsTrue(metrics.HasFlag(TelemetryMetrics.CpuUsage));
            Assert.IsTrue(metrics.HasFlag(TelemetryMetrics.GpuUsage));
            Assert.IsTrue(metrics.HasFlag(TelemetryMetrics.Temperatures));
            Assert.IsTrue(TelemetryCoordinator.HasUiDemand);
        }
        finally
        {
            TelemetryCoordinator.SetDemand(TelemetryDemand.TrayTooltip, false);
        }
    }
}
