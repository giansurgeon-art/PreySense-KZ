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
    public void MinimumIsTheRequestsShareOfTheMeasuredMaximum()
    {
        var phn = FanRpmCalibration.Phn16_73;
        Assert.AreEqual(0, FanRpmCalibration.MinimumRpm(0, phn.MaxRpm(gpu: false)), "0 % adds nothing to the firmware's own speed.");
        Assert.AreEqual(3162, FanRpmCalibration.MinimumRpm(50, phn.MaxRpm(gpu: false)));
        Assert.AreEqual(6073, FanRpmCalibration.MinimumRpm(100, phn.MaxRpm(gpu: true)));
        Assert.AreEqual(6323, FanRpmCalibration.MinimumRpm(150, phn.CpuMaxRpm), "Requests clamp to 100 %.");
    }
}
