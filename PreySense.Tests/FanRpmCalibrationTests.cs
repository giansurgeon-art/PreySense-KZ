using PreySense.Mode;

namespace PreySense.Tests;

[TestClass]
public class FanRpmCalibrationTests
{
    [TestMethod]
    public void MatchesThePhn16_73ByProductOrBoardOnly()
    {
        Assert.AreSame(FanRpmCalibration.Phn16_73, FanRpmCalibration.For("Predator PHN16-73", null));
        Assert.AreSame(FanRpmCalibration.Phn16_73, FanRpmCalibration.For(null, "Macan_ARX"));
        Assert.IsNull(FanRpmCalibration.For("Predator PHN16S-71", "ZBJ-KQ"));
        Assert.IsNull(FanRpmCalibration.For("Predator PHN16-731", null), "Exact model name only.");
        Assert.IsNull(FanRpmCalibration.For(null, null));
    }

    [TestMethod]
    public void EstimatesInterpolateTheMeasuredPointsPerMode()
    {
        var calibration = FanRpmCalibration.Phn16_73;
        // Performance (0x04), CPU: 1998 / 4216 / 6323 at 0 / 50 / 100 %.
        Assert.AreEqual(1998, calibration.Estimate(0x04, gpu: false, 0));
        Assert.AreEqual(3107, calibration.Estimate(0x04, gpu: false, 25));
        Assert.AreEqual(4216, calibration.Estimate(0x04, gpu: false, 50));
        Assert.AreEqual(6323, calibration.Estimate(0x04, gpu: false, 100));
        Assert.AreEqual(6323, calibration.Estimate(0x04, gpu: false, 150), "Requests clamp to 100 %.");
        // The same request maps differently per mode: Quiet stops at 0 % and runs slower at 50 %.
        Assert.AreEqual(0, calibration.Estimate(0x00, gpu: false, 0));
        Assert.IsLessThan(calibration.Estimate(0x04, false, 50)!.Value, calibration.Estimate(0x00, false, 50)!.Value);
        Assert.AreEqual(3024, calibration.Estimate(0x06, gpu: true, 50));
        Assert.IsNull(calibration.Estimate(0x02, gpu: false, 50), "Unmeasured modes have no estimate.");
    }
}
