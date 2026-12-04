using PreySense.Core.Driver;

namespace PreySense.Tests;

[TestClass]
public class GpuBaselineAndSummaryTests
{
    [TestMethod]
    public void CreatingTheNvidiaControlDoesNotEnumerateAdapters()
    {
        // NVAPI discovery waits for a confirmed D0 sample; construction alone must not touch the dGPU.
        using var gpu = new PreySense.Gpu.NvidiaGpuControl();
        Assert.IsFalse(gpu.IsValid);
    }

    [TestMethod]
    public void DiscreteOnlyDisplayNeedsNvidiaStartedAndTheIntegratedGpuNot()
    {
        static bool Only(params (bool, bool, bool)[] adapters) => PreySense.Helpers.DeviceHelper.IsDiscreteOnly(adapters);
        Assert.IsFalse(Only((true, false, true), (false, true, true)), "Optimus: both started.");
        Assert.IsTrue(Only((true, false, false), (false, true, true)), "BIOS dGPU only: the iGPU is present but stopped.");
        Assert.IsFalse(Only((true, false, true), (false, true, false)), "dGPU asleep or disabled.");
        Assert.IsTrue(Only((false, true, false)), "Nothing started: NVIDIA present and no iGPU.");
        Assert.IsFalse(Only(), "No display adapters.");
    }

    [TestMethod]
    public void NvmlDefaultUnitsAreConvertedWithoutAssumingEightyFiveWatts()
    {
        Assert.AreEqual(85, GpuPowerBaseline.FromMilliwatts(85000));
        Assert.AreEqual(115, GpuPowerBaseline.FromMilliwatts(115000));
        Assert.AreEqual(175, GpuPowerBaseline.FromMilliwatts(175000));
        Assert.IsNull(GpuPowerBaseline.FromMilliwatts(0));
        Assert.IsNull(GpuPowerBaseline.FromMilliwatts(uint.MaxValue));
        Assert.IsNull(GpuPowerBaseline.VerifiedSavedWatts(null));
        Assert.IsNull(GpuPowerBaseline.VerifiedSavedWatts(0));
        Assert.AreEqual(85, GpuPowerBaseline.VerifiedSavedWatts(85));
        Assert.AreEqual(115, GpuPowerBaseline.VerifiedSavedWatts(115));
    }

}
