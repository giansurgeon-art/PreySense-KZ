using PreySense.Mode;

namespace PreySense.Tests;

[TestClass]
public class FanCurveFollowerTests
{
    [TestMethod]
    public void SmallChangesWaitForTheWriteIntervalAndGoOutTogether()
    {
        var follower = new FanCurveFollower();
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(50, 50, null, null, 1_000));
        // Idle wobble: small rises and falls are held.
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(56, 47, 50, 50, 2_000));
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(58, 44, 50, 50, 40_000));
        // A large fall waits for the interval since the last write.
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(58, 38, 50, 50, 60_999));
        // Then both fans' current requests go out in the same call.
        Assert.AreEqual((58, 38), follower.SelectDutyForWrite(58, 38, 50, 50, 61_000));
        Assert.AreEqual((58, 38), follower.SelectDutyForWrite(55, 40, 58, 38, 62_000));
    }

    [TestMethod]
    public void ChangesPendingForTheIntervalAreSentEvenWhenSmall()
    {
        var follower = new FanCurveFollower();
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(50, 50, null, null, 1_000));
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(53, 50, 50, 50, 70_000));
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(53, 50, 50, 50, 129_999));
        Assert.AreEqual((53, 50), follower.SelectDutyForWrite(53, 50, 50, 50, 130_000));
    }

    [TestMethod]
    [DataRow(50, 60)]
    [DataRow(99, 100)]
    [DataRow(20, 75)]
    public void LargeRisesAndFullSpeedAreImmediateEvenRightAfterAWrite(int applied, int requested)
    {
        var follower = new FanCurveFollower();
        Assert.AreEqual((applied, applied), follower.SelectDutyForWrite(applied, applied, null, null, 1_000));
        Assert.AreEqual((requested, applied), follower.SelectDutyForWrite(requested, applied, applied, applied, 1_500));
    }

    [TestMethod]
    [DataRow(50, 55)]
    [DataRow(50, 41)]
    [DataRow(5, 0)]
    public void OtherChangesWaitRightAfterAWrite(int applied, int requested)
    {
        var follower = new FanCurveFollower();
        Assert.AreEqual((applied, applied), follower.SelectDutyForWrite(applied, applied, null, null, 1_000));
        Assert.AreEqual((applied, applied), follower.SelectDutyForWrite(requested, applied, applied, applied, 1_500));
    }

    [TestMethod]
    [DataRow(50, 40)]
    [DataRow(5, 0)]
    public void LargeFallsAndZeroGoOutOnceTheIntervalHasPassed(int applied, int requested)
    {
        var follower = new FanCurveFollower();
        Assert.AreEqual((applied, applied), follower.SelectDutyForWrite(applied, applied, null, null, 1_000));
        Assert.AreEqual((requested, applied), follower.SelectDutyForWrite(requested, applied, applied, applied, 61_000));
    }

    [TestMethod]
    public void MatchingTheAppliedDutyAndResettingTheProfileClearPendingTime()
    {
        var follower = new FanCurveFollower();
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(50, 50, null, null, 1_000));
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(51, 51, 50, 50, 2_000));
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(50, 51, 50, 50, 3_000));
        // The CPU's pending time restarted at 4 s, the GPU's is still from 2 s.
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(51, 51, 50, 50, 4_000));
        Assert.AreEqual((51, 51), follower.SelectDutyForWrite(51, 51, 50, 50, 62_000));
        follower.Reset();
        Assert.AreEqual((50, 50), follower.SelectDutyForWrite(51, 51, 50, 50, 63_000));
    }

    private static List<FanCurvePoint> P(params (int C, int D)[] points) =>
        points.Select(point => new FanCurvePoint(point.C, point.D)).ToList();

    // CPU: 10 % below 50 °C, then (50, 20) (60, 60) (70, 100). GPU: 30 % below 90 °C, then (90, 100).
    private static FanCurveProfile Profile(FanCurveInterpolation interpolation = FanCurveInterpolation.Stepped,
        int hysteresis = 3, int delay = 0) => new()
    {
        Interpolation = interpolation,
        HysteresisCelsius = hysteresis,
        DecreaseDelaySeconds = delay,
        CpuPoints = P((50, 20), (60, 60), (70, 100)),
        CpuLeadInPercent = 10,
        GpuPoints = P((90, 100)),
        GpuLeadInPercent = 30
    };

    [TestMethod]
    public void EachFanFollowsItsOwnCurveAndTemperature()
    {
        var follower = new FanCurveFollower();
        var profile = Profile(hysteresis: 0);
        Assert.AreEqual((100, 30, 3), follower.EvaluateProfile(75, 45, profile, 1));
        Assert.AreEqual(3, follower.CpuStage);
        Assert.AreEqual(0, follower.GpuStage, "A cool GPU stays on its lead-in.");
        follower.Reset();
        Assert.AreEqual((10, 100, 1), follower.EvaluateProfile(45, 95, profile, 1));
        Assert.IsNull(follower.CpuPendingStage);
    }

    [TestMethod]
    public void MissingGpuTemperatureFallsBackToCpu()
    {
        var follower = new FanCurveFollower();
        var profile = Profile(hysteresis: 0);
        Assert.AreEqual(100, follower.EvaluateProfile(95, 0, profile, 1).GpuPercent);
    }

    [TestMethod]
    public void LeadInHoldsUntilTheFirstPoint()
    {
        var follower = new FanCurveFollower();
        var profile = Profile();
        Assert.AreEqual(10, follower.EvaluateProfile(49, 40, profile, 1).CpuPercent);
        Assert.AreEqual(0, follower.CpuStage);
        Assert.AreEqual(20, follower.EvaluateProfile(50, 40, profile, 2).CpuPercent);
        Assert.AreEqual(1, follower.CpuStage);
    }

    [TestMethod]
    public void SteppedRisesAtOnceAndFallsOnlyAfterTheHysteresis()
    {
        var follower = new FanCurveFollower();
        var profile = Profile(hysteresis: 3);
        Assert.AreEqual(60, follower.EvaluateProfile(65, 40, profile, 1).CpuPercent);
        Assert.AreEqual(60, follower.EvaluateProfile(58, 40, profile, 2).CpuPercent, "58 °C is within 3 °C of the 60 °C point.");
        Assert.AreEqual(20, follower.EvaluateProfile(57, 40, profile, 3).CpuPercent);
        Assert.AreEqual(20, follower.EvaluateProfile(48, 40, profile, 4).CpuPercent);
        Assert.AreEqual(10, follower.EvaluateProfile(47, 40, profile, 5).CpuPercent, "47 °C is 3 °C below the 50 °C point.");
    }

    [TestMethod]
    public void SteppedCurveWithoutHysteresisDropsBelowThePointOnly()
    {
        var follower = new FanCurveFollower();
        var profile = Profile(hysteresis: 0);
        Assert.AreEqual(20, follower.EvaluateProfile(50, 50, profile, 1).CpuPercent);
        Assert.AreEqual(20, follower.EvaluateProfile(50, 50, profile, 2).CpuPercent);
        Assert.AreEqual(10, follower.EvaluateProfile(49, 49, profile, 3).CpuPercent);
    }

    [TestMethod]
    public void LinearCurveRampsBetweenPointsAndHoldsOutsideThem()
    {
        var points = Profile().CpuPoints;
        Assert.AreEqual(10, FanCurveMath.RequestAt(points, 10, FanCurveInterpolation.Linear, 45));
        Assert.AreEqual(20, FanCurveMath.RequestAt(points, 10, FanCurveInterpolation.Linear, 50));
        Assert.AreEqual(40, FanCurveMath.RequestAt(points, 10, FanCurveInterpolation.Linear, 55));
        Assert.AreEqual(80, FanCurveMath.RequestAt(points, 10, FanCurveInterpolation.Linear, 65));
        Assert.AreEqual(100, FanCurveMath.RequestAt(points, 10, FanCurveInterpolation.Linear, 70));
        Assert.AreEqual(100, FanCurveMath.RequestAt(points, 10, FanCurveInterpolation.Linear, 90));
    }

    [TestMethod]
    public void LinearCurveWaitsForTheHysteresisBeforeSlowingDown()
    {
        var follower = new FanCurveFollower();
        var profile = Profile(FanCurveInterpolation.Linear, hysteresis: 3);
        profile.GpuPoints = profile.CpuPoints.ConvertAll(point => point.Copy());
        profile.GpuLeadInPercent = 10;
        Assert.AreEqual(80, follower.EvaluateProfile(65, 65, profile, 1).CpuPercent);
        Assert.AreEqual(80, follower.EvaluateProfile(63, 63, profile, 2).CpuPercent);
        Assert.AreEqual(68, follower.EvaluateProfile(63, 62, profile, 3).GpuPercent);
        Assert.AreEqual(88, follower.EvaluateProfile(67, 67, profile, 4).CpuPercent);
    }

    [TestMethod]
    public void DecreaseDelayHoldsTheHigherRequestUntilItExpires()
    {
        var follower = new FanCurveFollower();
        var profile = Profile(hysteresis: 0, delay: 5);
        Assert.AreEqual(100, follower.EvaluateProfile(75, 75, profile, 1_000).CpuPercent);
        Assert.AreEqual(100, follower.EvaluateProfile(55, 55, profile, 2_000).CpuPercent);
        Assert.AreEqual(100, follower.EvaluateProfile(55, 55, profile, 6_999).CpuPercent);
        Assert.AreEqual(20, follower.EvaluateProfile(55, 55, profile, 7_000).CpuPercent);
        Assert.AreEqual(100, follower.EvaluateProfile(75, 75, profile, 7_500).CpuPercent);
    }

    [TestMethod]
    public void RuntimeMatchesTheGraphAtSteadyTemperatures()
    {
        // Parity: with no hysteresis history, the follower requests exactly what the editor draws.
        foreach (var interpolation in new[] { FanCurveInterpolation.Stepped, FanCurveInterpolation.Linear })
        {
            var profile = Profile(interpolation, hysteresis: 0);
            var outline = FanCurveMath.Outline(profile.CpuPoints, profile.CpuLeadInPercent, interpolation);
            for (int celsius = FanCurveMath.MinCelsius; celsius <= FanCurveMath.MaxCelsius; celsius++)
            {
                var follower = new FanCurveFollower();
                int runtime = follower.EvaluateProfile(celsius, celsius, profile, 1).CpuPercent;
                Assert.AreEqual(profile.RequestAt(gpu: false, celsius), runtime, $"{interpolation} at {celsius} °C");
                Assert.AreEqual(runtime, OutlineAt(outline, celsius), 0.5, $"graph {interpolation} at {celsius} °C");
            }
        }
    }

    // Value of the drawn outline at a temperature: after any jump at that exact temperature.
    private static double OutlineAt(IReadOnlyList<(double Celsius, double Duty)> outline, double celsius)
    {
        for (int i = outline.Count - 1; i >= 0; i--)
        {
            if (outline[i].Celsius > celsius) continue;
            if (outline[i].Celsius == celsius || i == outline.Count - 1) return outline[i].Duty;
            var (c0, d0) = outline[i];
            var (c1, d1) = outline[i + 1];
            return c1 == c0 ? d1 : d0 + (d1 - d0) * (celsius - c0) / (c1 - c0);
        }
        return outline[0].Duty;
    }

    [TestMethod]
    public void NewProfilesKeepFactoryTemperaturesWithZeroRequests()
    {
        var balanced = FanCurveProfile.CreateDefault(1);
        CollectionAssert.AreEqual(new[] { 56, 65, 72, 78, 84, 89 }, balanced.CpuPoints.Select(p => p.TemperatureC).ToArray());
        CollectionAssert.AreEqual(new[] { 50, 56, 62, 68, 73, 77 }, balanced.GpuPoints.Select(p => p.TemperatureC).ToArray());
        Assert.IsTrue(balanced.CpuPoints.All(p => p.DutyPercent == 0));
        Assert.AreEqual(0, balanced.CpuLeadInPercent);
        CollectionAssert.AreEqual(
            FanCurveProfile.CreateDefault(0).CpuPoints.Select(p => p.TemperatureC).ToArray(),
            FanCurveProfile.CreateDefault(6).CpuPoints.Select(p => p.TemperatureC).ToArray());
    }

    [TestMethod]
    public void PerModeMaxChoiceDoesNotReplaceSavedCurvesOrLeakToAnotherProfile()
    {
        var turbo = new FanCurveProfile { ControlMode = FanControlMode.Max, CpuPoints = P((60, 40)) };
        var balanced = new FanCurveProfile();
        var draft = turbo.Copy();
        Assert.AreEqual(FanControlMode.Max, draft.ControlMode);
        Assert.AreEqual(FanControlMode.Auto, balanced.ControlMode);
        draft.ControlMode = FanControlMode.Custom;
        draft.CpuPoints[0].DutyPercent = 90;
        Assert.AreEqual(FanControlMode.Max, turbo.ControlMode);
        Assert.AreEqual(40, turbo.CpuPoints[0].DutyPercent, "Copy() must not share points.");
    }

    [TestMethod]
    public void DecodeControlModePrefersSavedValue()
    {
        Assert.AreEqual(FanControlMode.Max, FanCurveStorage.DecodeControlMode(1, false, false, 0));
        Assert.AreEqual(FanControlMode.Custom, FanCurveStorage.DecodeControlMode(2, false, true, 0));
        Assert.AreEqual(FanControlMode.Auto, FanCurveStorage.DecodeControlMode(null, false, true, 1));
        Assert.AreEqual(FanControlMode.Max, FanCurveStorage.DecodeControlMode(null, true, true, 1));
    }

    [TestMethod]
    public void CurveBehaviorIsClampedAndCopied()
    {
        var profile = Profile(FanCurveInterpolation.Linear, hysteresis: 50, delay: 99);
        profile.Normalize(1);
        Assert.AreEqual(FanCurveProfile.MaxHysteresisCelsius, profile.HysteresisCelsius);
        Assert.AreEqual(FanCurveProfile.MaxDecreaseDelaySeconds, profile.DecreaseDelaySeconds);
        var copy = profile.Copy();
        Assert.AreEqual(FanCurveInterpolation.Linear, copy.Interpolation);
        Assert.AreEqual(profile.HysteresisCelsius, copy.HysteresisCelsius);
        Assert.AreEqual(profile.DecreaseDelaySeconds, copy.DecreaseDelaySeconds);
        Assert.AreEqual(10, copy.CpuLeadInPercent);
    }

    [TestMethod]
    public void NormalizeSortsDeduplicatesCapsAndKeepsRequestsNonDecreasing()
    {
        int leadIn = 30;
        var points = FanCurveMath.Normalize(
            P((70, 50), (50, 10), (50, 40), (130, 90), (60, 20), (20, 5)), ref leadIn);
        CollectionAssert.AreEqual(new[] { 40, 50, 51, 60, 70, 100 }, points.Select(p => p.TemperatureC).ToArray());
        CollectionAssert.AreEqual(new[] { 30, 30, 40, 40, 50, 90 }, points.Select(p => p.DutyPercent).ToArray());

        int lead = 0;
        var many = FanCurveMath.Normalize(Enumerable.Range(0, 20).Select(i => new FanCurvePoint(40 + i * 3, i)), ref lead);
        Assert.HasCount(FanCurveMath.MaxPointsPerFan, many);
    }

    [TestMethod]
    public void EmptyCurveFallsBackToTheModeDefaults()
    {
        var profile = new FanCurveProfile { CpuPoints = new(), GpuPoints = P((70, 40)) };
        profile.Normalize(4);
        CollectionAssert.AreEqual(FanCurveProfile.CreateDefault(4).CpuPoints.Select(p => p.TemperatureC).ToArray(),
            profile.CpuPoints.Select(p => p.TemperatureC).ToArray());
        Assert.HasCount(1, profile.GpuPoints);
    }

    [TestMethod]
    public void CopyCurveCopiesPointsAndLeadInToTheOtherFan()
    {
        var profile = Profile();
        profile.CopyCurve(fromGpu: false);
        CollectionAssert.AreEqual(profile.CpuPoints.Select(p => (p.TemperatureC, p.DutyPercent)).ToArray(),
            profile.GpuPoints.Select(p => (p.TemperatureC, p.DutyPercent)).ToArray());
        Assert.AreEqual(10, profile.GpuLeadInPercent);
        profile.GpuPoints[0].DutyPercent = 99;
        Assert.AreEqual(20, profile.CpuPoints[0].DutyPercent, "The copy is independent.");
    }

    [TestMethod]
    public void LegacyStagesMigrateToPerFanPoints()
    {
        // Stage i's request starts at stage i-1's rise; the chain ends at the first disabled rise.
        var stages = new[]
        {
            new FanStage { CpuRiseC = 55, GpuRiseC = 50, CpuTargetRpm = 640, GpuTargetRpm = 0 },
            new FanStage { CpuRiseC = 65, GpuRiseC = 127, CpuTargetRpm = 1280, GpuTargetRpm = 3200 },
            new FanStage { CpuRiseC = 127, GpuRiseC = 127, CpuTargetRpm = 3200, GpuTargetRpm = 6400 },
        };
        var (cpu, cpuLead) = FanCurveMath.FromStages(stages, gpu: false);
        var (gpu, gpuLead) = FanCurveMath.FromStages(stages, gpu: true);
        Assert.AreEqual(10, cpuLead);
        CollectionAssert.AreEqual(new[] { (55, 20), (65, 50) }, cpu.Select(p => (p.TemperatureC, p.DutyPercent)).ToArray());
        Assert.AreEqual(0, gpuLead);
        CollectionAssert.AreEqual(new[] { (50, 50) }, gpu.Select(p => (p.TemperatureC, p.DutyPercent)).ToArray());
    }
}
