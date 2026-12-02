using PreySense.Core.Configuration;
using PreySense.Mode;

namespace PreySense.Tests;

[TestClass]
public class FanDefaultRequestTests
{
    [TestMethod]
    [DataRow((byte)0)]
    [DataRow((byte)1)]
    [DataRow((byte)4)]
    [DataRow((byte)5)]
    [DataRow((byte)6)]
    public void DefaultAndResetRequestsAreZeroAtEveryTemperature(byte mode)
    {
        var reset = FanCurveProfile.CreateDefault(mode);
        Assert.AreEqual(FanControlMode.Auto, reset.ControlMode);
        Assert.IsNotEmpty(reset.CpuPoints);
        Assert.IsNotEmpty(reset.GpuPoints);
        // Hot samples must not reinterpret factory reference RPMs as percentages.
        var follower = new FanCurveFollower();
        foreach (int temperature in new[] { 35, 55, 70, 90, 125 })
        {
            var (cpu, gpu, _) = follower.EvaluateProfile(temperature, temperature, reset, temperature);
            Assert.AreEqual(0, cpu);
            Assert.AreEqual(0, gpu);
        }
    }

    [TestMethod]
    public void MissingCurvesFallBackToZeroRequestDefaults()
    {
        var missing = new FanCurveProfile { CpuPoints = null!, GpuPoints = null! };
        missing.Normalize(5);
        Assert.IsNotEmpty(missing.CpuPoints);
        Assert.IsTrue(missing.CpuPoints.Concat(missing.GpuPoints).All(point => point.DutyPercent == 0));
    }

    [TestMethod]
    public void NewConfigurationPersistsZeroRequestsAcrossEveryPerformanceMode()
    {
        var config = new PreySenseConfig();
        foreach (var mode in new[] { config.Fans.Quiet, config.Fans.Eco, config.Fans.Balanced,
                     config.Fans.Performance, config.Fans.Turbo })
        {
            Assert.IsNull(mode.Stages, "New configurations are written in the points format.");
            Assert.IsNotNull(mode.CpuPoints);
            Assert.IsNotEmpty(mode.CpuPoints);
            Assert.IsNotNull(mode.GpuPoints);
            Assert.IsTrue(mode.CpuPoints.Concat(mode.GpuPoints).All(point => point.DutyPercent == 0));
            Assert.AreEqual(0, mode.CpuLeadInPercent);
        }
    }

    [TestMethod]
    public void ResetRequestsDoNotMutateFactoryReferenceData()
    {
        var before = FanCurveProfile.DefaultStages(1);
        var reset = FanCurveProfile.CreateDefault(1);
        reset.CpuPoints[0].DutyPercent = 50;
        var after = FanCurveProfile.DefaultStages(1);
        Assert.AreEqual(1800, before[1].CpuTargetRpm);
        Assert.AreEqual(1800, after[1].CpuTargetRpm);
        Assert.AreNotSame(before[1], after[1]);
        Assert.AreEqual(0, FanCurveProfile.CreateDefault(1).CpuPoints[0].DutyPercent);
    }
}
