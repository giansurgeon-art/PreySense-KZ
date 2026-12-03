using PreySense.Helpers;

namespace PreySense.Tests;

[TestClass]
public class BatteryHealthControlTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void HealthModeIsReadIndependentlyOfCalibrationMode(int mode)
    {
        Assert.AreEqual(mode, WmiController.DecodeBatteryHealthMode(0x03, [0, 0], [(byte)mode, 1, 0, 0, 0]));
    }

    [TestMethod]
    public void UnknownOrInvalidReadbackCannotBeTreatedAsAnAppliedLimit()
    {
        byte[] disabled = [0, 0, 0, 0, 0];
        Assert.IsNull(WmiController.DecodeBatteryHealthMode(0x02, [0, 0], disabled));
        Assert.IsNull(WmiController.DecodeBatteryHealthMode(0x01, [1, 0], disabled));
        Assert.IsNull(WmiController.DecodeBatteryHealthMode(0x01, [0, 1], disabled));
        Assert.IsNull(WmiController.DecodeBatteryHealthMode(0x01, null, disabled));
        Assert.IsNull(WmiController.DecodeBatteryHealthMode(0x01, [0, 0], null));
        Assert.IsNull(WmiController.DecodeBatteryHealthMode(0x01, [0, 0], [0]));
        Assert.IsNull(WmiController.DecodeBatteryHealthMode(0x01, [0, 0], [0xFF, 0, 0, 0, 0]));
    }
}
