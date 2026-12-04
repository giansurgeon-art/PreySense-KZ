using PreySense.Core.Services;
using PreySense.Frontend.Views;

namespace PreySense.Tests;

[TestClass]
public class PowerWindowTests
{
    [TestMethod]
    public void CpuIsShownAgainstPl2WithAMarkerAtPl1()
    {
        var texts = PowerWindow.Format(TelemetrySnapshot.Empty with
        {
            IsValid = true, CpuPkgPowerWatts = 57.5f, CpuPl1Watts = 55, CpuPl2Watts = 115, CpuThrottleReasons = 0x400
        });
        Assert.AreEqual("58 W", texts.CpuPower);
        Assert.AreEqual("PL1 55 W · PL2 115 W", texts.CpuLimits);
        Assert.AreEqual(57.5 / 115, texts.CpuFraction, 1e-6);
        Assert.AreEqual(55.0 / 115, texts.CpuPl1Fraction!.Value, 1e-6);
        Assert.AreNotEqual("—", texts.CpuReason);
    }

    [TestMethod]
    public void AnAsleepGpuReadsZeroWithoutBeingQueried()
    {
        var texts = PowerWindow.Format(TelemetrySnapshot.Empty with { IsValid = true, CpuPkgPowerWatts = 8f });
        Assert.AreEqual("0 W", texts.GpuPower);
        Assert.AreEqual(0, texts.GpuFraction);
        Assert.AreEqual(texts.GpuLimits, texts.GpuReason, "Both say the GPU is asleep.");
        Assert.IsNull(texts.CpuPl1Fraction);
    }

    [TestMethod]
    public void GpuIsShownAgainstTheDriverLimit()
    {
        var texts = PowerWindow.Format(TelemetrySnapshot.Empty with
        {
            IsValid = true, GpuPowerWatts = 112.4f, GpuPowerLimitWatts = 115f, GpuThrottleReasons = 0x004, GpuUsage = 97
        });
        Assert.AreEqual("112 W", texts.GpuPower);
        StringAssert.Contains(texts.GpuLimits, "115 W");
        Assert.AreEqual(112.4 / 115, texts.GpuFraction, 1e-6);
    }

    [TestMethod]
    public void ReasonsAreNamedAndIdleIsNotALimit()
    {
        Assert.AreEqual("—", PowerWindow.CpuReason(null));
        Assert.AreNotEqual(PowerWindow.CpuReason(0), PowerWindow.CpuReason(0x400));
        StringAssert.Contains(PowerWindow.CpuReason(0x401), " · ", "Power and thermal together are both listed.");
        StringAssert.Contains(PowerWindow.CpuReason(0x004), "PROCHOT");
        Assert.AreNotEqual(PowerWindow.GpuReason(0x001), PowerWindow.GpuReason(0x004));
        Assert.AreEqual(PowerWindow.GpuReason(0x004), PowerWindow.GpuReason(0x005), "Idle drops out when a real limit is active.");
        Assert.AreEqual(PowerWindow.CpuReason(0), PowerWindow.GpuReason(0));
    }

    [TestMethod]
    [DoNotParallelize]
    public void TheWindowAsksOnlyForPowerReadings()
    {
        TelemetryCoordinator.Reset();
        try
        {
            TelemetryCoordinator.SetDemand(TelemetryDemand.PowerWindow, true);
            Assert.AreEqual(TelemetryCoordinator.PowerWindowMetrics, TelemetryCoordinator.RequestedMetrics);
            Assert.IsTrue(TelemetryCoordinator.HasUiDemand);
        }
        finally { TelemetryCoordinator.Reset(); }
    }
}
