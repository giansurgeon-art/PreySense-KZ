using System.Text.Json;
using PreySense.Core.Configuration;
using PreySense.Mode;

namespace PreySense.Tests;

[TestClass]
public class FanCurveStorageTests
{
    private static (int, int)[] Shape(IEnumerable<FanCurvePoint> points) =>
        points.Select(point => (point.TemperatureC, point.DutyPercent)).ToArray();

    [TestMethod]
    [DataRow((byte)0)]
    [DataRow((byte)1)]
    [DataRow((byte)4)]
    [DataRow((byte)5)]
    [DataRow((byte)6)]
    public void PointsRoundTripThroughJsonForEveryMode(byte mode)
    {
        var original = FanCurveProfile.CreateDefault(mode);
        original.CpuPoints[0].DutyPercent = 15;
        original.GpuLeadInPercent = 5;
        original.Normalize(mode);
        var config = new ModeFanCurveConfig();
        config.StoreCurves(original);
        string json = JsonSerializer.Serialize(config);
        StringAssert.DoesNotMatch(json, new System.Text.RegularExpressions.Regex("\"Stages\""), "Legacy stages are no longer written.");

        var restored = FanCurveProfile.CreateDefault(mode);
        JsonSerializer.Deserialize<ModeFanCurveConfig>(json)!.ApplyCurvesTo(restored);
        restored.Normalize(mode);
        CollectionAssert.AreEqual(Shape(original.CpuPoints), Shape(restored.CpuPoints));
        CollectionAssert.AreEqual(Shape(original.GpuPoints), Shape(restored.GpuPoints));
        Assert.AreEqual(5, restored.GpuLeadInPercent);
    }

    [TestMethod]
    public void LegacyStagesMigrateWithTheSameRequestsAtEveryTemperature()
    {
        // A saved curve in the previous shared-stage format: lead-in 10/0 %, then rising requests.
        const string saved = """
            {"ControlMode":2,"Stages":[
              {"CpuTempC":55,"GpuTempC":50,"CpuDutyPercent":10,"GpuDutyPercent":0},
              {"CpuTempC":65,"GpuTempC":60,"CpuDutyPercent":30,"GpuDutyPercent":25},
              {"CpuTempC":127,"GpuTempC":127,"CpuDutyPercent":70,"GpuDutyPercent":80}]}
            """;
        var stored = JsonSerializer.Deserialize<ModeFanCurveConfig>(saved)!;
        Assert.IsNull(stored.CpuPoints);
        var profile = FanCurveProfile.CreateDefault(1);
        profile.ApplyLegacyStages(stored.Stages!.Select(stage => stage.ToFanStage()).ToArray());
        profile.Normalize(1);

        Assert.AreEqual(10, profile.CpuLeadInPercent);
        CollectionAssert.AreEqual(new[] { (55, 30), (65, 70) }, Shape(profile.CpuPoints));
        Assert.AreEqual(0, profile.GpuLeadInPercent);
        CollectionAssert.AreEqual(new[] { (50, 25), (60, 80) }, Shape(profile.GpuPoints));
        // Same steady requests the stage follower produced: lead-in below the first trip, then each stage.
        Assert.AreEqual(10, profile.RequestAt(gpu: false, 54));
        Assert.AreEqual(30, profile.RequestAt(gpu: false, 60));
        Assert.AreEqual(70, profile.RequestAt(gpu: false, 100));
        Assert.AreEqual(80, profile.RequestAt(gpu: true, 60));
    }

    [TestMethod]
    public void SavedPointsWinOverLegacyStagesAndSavingDropsThem()
    {
        var config = new ModeFanCurveConfig
        {
            Stages = [new FanStageConfig { CpuTempC = 60, GpuTempC = 60, CpuDutyPercent = 90, GpuDutyPercent = 90 }],
            CpuPoints = [new FanPointConfig { TempC = 70, DutyPercent = 40 }]
        };
        var profile = FanCurveProfile.CreateDefault(1);
        config.ApplyCurvesTo(profile);
        CollectionAssert.AreEqual(new[] { (70, 40) }, Shape(profile.CpuPoints));
        config.StoreCurves(profile);
        Assert.IsNull(config.Stages);
    }

    [TestMethod]
    public void CloneDoesNotSharePoints()
    {
        var config = new ModeFanCurveConfig { CpuPoints = [new FanPointConfig { TempC = 60, DutyPercent = 10 }] };
        var clone = config.Clone();
        clone.CpuPoints![0].DutyPercent = 99;
        Assert.AreEqual(10, config.CpuPoints[0].DutyPercent);
    }
}
