using PreySense.Mode;

namespace PreySense.Tests;

[TestClass]
public class FanCurveFollowerTests
{
    [TestMethod]
    public void ProgressReportsImmediateIndependentStagesAndNoPendingState()
    {
        var follower = new FanCurveFollower();
        var stages = FanCurveProfile.DefaultStages(1);
        follower.Evaluate(65, 40, stages, 2, 1000);
        Assert.AreEqual(2, follower.CpuStage);
        Assert.IsNull(follower.CpuPendingStage);
        Assert.AreEqual(0, follower.GpuStage);
        Assert.IsNull(follower.GpuPendingStage);
        follower.Evaluate(65, 40, stages, 2, 3000);
        Assert.AreEqual(2, follower.CpuStage);
        Assert.IsNull(follower.CpuPendingStage);
        follower.Reset();
        Assert.AreEqual(0, follower.CpuStage);
        Assert.IsNull(follower.CpuPendingStage);
    }
    private static FanStage[] Balanced() => FanCurveProfile.DefaultStages(1);

    [TestMethod]
    public void UnsynchronizedFansUseTheirOwnTemperatureRegardlessOfLegacyDelay()
    {
        var stages = new[]
        {
            new FanStage { CpuRiseC = 75, GpuRiseC = 90, CpuTargetRpm = 1920, GpuTargetRpm = 1920 },
            new FanStage { CpuRiseC = 127, GpuRiseC = 127, CpuTargetRpm = 6400, GpuTargetRpm = 6400 }
        };
        var follower = new FanCurveFollower();
        Assert.AreEqual((100, 30, 1), follower.Evaluate(90, 45, stages, 0, 0));
        Assert.AreEqual((30, 100, 1), follower.Evaluate(45, 95, stages, 0, 1));
        follower.Reset();
        Assert.AreEqual((100, 30, 1), follower.Evaluate(90, 45, stages, 2, 0));
        Assert.AreEqual((100, 100, 1), follower.Evaluate(90, 95, stages, 2, 1000));
        Assert.AreEqual((100, 100, 1), follower.Evaluate(90, 95, stages, 2, 2000));
        Assert.AreEqual((100, 100, 1), follower.Evaluate(90, 95, stages, 2, 3000));
    }

    [TestMethod]
    public void InitialHotSampleIsImmediateDespiteLegacyDelay()
    {
        var follower = new FanCurveFollower();
        var stages = Balanced();
        Assert.AreEqual(1, follower.Evaluate(56, 40, stages, 2, 0).Stage);
        Assert.AreEqual(1, follower.Evaluate(56, 40, stages, 2, 1999).Stage);
        Assert.AreEqual(1, follower.Evaluate(56, 40, stages, 2, 2000).Stage);
    }

    [TestMethod]
    public void StageZeroStaysStoppedUntilRiseTrip()
    {
        var follower = new FanCurveFollower();
        var stages = Balanced();
        var (cpu, gpu, stage) = follower.Evaluate(40, 40, stages, 0, 0);
        Assert.AreEqual(0, stage);
        Assert.AreEqual(0, cpu);
        Assert.AreEqual(0, gpu);
        (cpu, gpu, stage) = follower.Evaluate(56, 40, stages, 0, 1000);
        Assert.AreEqual(1, stage);
        Assert.AreEqual(FanStage.RpmToDuty(1800, FanStage.CpuMaxRpm), cpu);
        Assert.AreEqual(0, gpu);
    }

    [TestMethod]
    public void IndependentFansEvaluateTheirOwnDuties()
    {
        var follower = new FanCurveFollower();
        var stages = Balanced();
        int cpuDuty = FanStage.RpmToDuty(1800, FanStage.CpuMaxRpm);
        int gpuDuty = FanStage.RpmToDuty(1850, FanStage.GpuMaxRpm);
        Assert.AreNotEqual(cpuDuty, gpuDuty);

        var (indCpu, indGpu, _) = follower.Evaluate(56, 40, stages, 0, 2000);
        Assert.AreEqual(cpuDuty, indCpu);
        Assert.AreEqual(stages[0].GpuDutyPercent, indGpu, "A cool GPU must stay on its own stage.");
    }

    [TestMethod]
    public void GpuRiseAloneAdvancesStage()
    {
        var follower = new FanCurveFollower();
        var stages = Balanced();
        var (_, _, stage) = follower.Evaluate(40, 50, stages, 0, 0);
        Assert.AreEqual(1, stage);
    }

    [TestMethod]
    public void RetreatUsesPreviousRisePerSensor()
    {
        var follower = new FanCurveFollower();
        var stages = Balanced();
        follower.Evaluate(65, 56, stages, 0, 0);
        var (_, _, stage) = follower.Evaluate(65, 56, stages, 0, 1000);
        Assert.AreEqual(2, stage);
        // GPU still at 56 keeps GPU at stage 2 (so Math.Max(_cpuStage, _gpuStage) remains 2).
        (_, _, stage) = follower.Evaluate(50, 56, stages, 0, 2000);
        Assert.AreEqual(2, stage);
        // Both below stage-1 rises → stage 1; still above stage-0 rises (56/50) → stay at 1.
        (_, _, stage) = follower.Evaluate(60, 52, stages, 0, 3000);
        Assert.AreEqual(1, stage);
        // Both below stage-0 rises → cold floor.
        (_, _, stage) = follower.Evaluate(40, 40, stages, 0, 4000);
        Assert.AreEqual(0, stage);
    }

    [TestMethod]
    public void StageChangesImmediatelyWithoutDelay()
    {
        var follower = new FanCurveFollower();
        var stages = Balanced();
        var (_, _, stage) = follower.Evaluate(40, 40, stages);
        Assert.AreEqual(0, stage);
        (_, _, stage) = follower.Evaluate(56, 40, stages);
        Assert.AreEqual(1, stage);
    }

    [TestMethod]
    public void LegacyDelayAndTimestampDoNotHoldStageChanges()
    {
        var follower = new FanCurveFollower();
        var stages = Balanced();
        follower.Evaluate(40, 40, stages, delaySeconds: 2, nowMs: 0);
        var (_, _, stage) = follower.Evaluate(56, 40, stages, delaySeconds: 2, nowMs: 500);
        Assert.AreEqual(1, stage);
        (_, _, stage) = follower.Evaluate(56, 40, stages, delaySeconds: 2, nowMs: 2499);
        Assert.AreEqual(1, stage);
        (_, _, stage) = follower.Evaluate(56, 40, stages, delaySeconds: 2, nowMs: 2500);
        Assert.AreEqual(1, stage);
    }

    [TestMethod]
    public void DisabledTripDoesNotAdvanceOnThatSensor()
    {
        var follower = new FanCurveFollower();
        var quiet = FanCurveProfile.DefaultStages(0);
        // Quiet stage 5: CPU rise 127, GPU rise 80 — only GPU can advance to stage 6.
        follower.Evaluate(90, 75, quiet, 0, 0);
        var (_, _, stage) = follower.Evaluate(100, 75, quiet, 0, 1000);
        Assert.IsLessThanOrEqualTo(5, stage);
        (_, _, stage) = follower.Evaluate(100, 80, quiet, 0, 2000);
        Assert.AreEqual(6, stage);
    }

    [TestMethod]
    public void NewProfilesKeepReferenceTemperaturesWithZeroCoolingRequests()
    {
        var balanced = FanCurveProfile.CreateDefault(1);
        Assert.HasCount(12, balanced.Stages);
        Assert.AreEqual(0, balanced.Stages[0].CpuTargetRpm);
        Assert.AreEqual(0, balanced.Stages[1].CpuDutyPercent);
        Assert.AreEqual(0, balanced.Stages[3].CpuDutyPercent);
        Assert.AreEqual(0, balanced.Stages[11].CpuDutyPercent);
        CollectionAssert.AreEqual(
            FanCurveProfile.DefaultStages(0).Select(s => s.CpuTargetRpm).ToArray(),
            FanCurveProfile.DefaultStages(6).Select(s => s.CpuTargetRpm).ToArray());
    }

    [TestMethod]
    public void PerModeMaxChoiceDoesNotReplaceSavedStagesOrLeakToAnotherProfile()
    {
        var turbo = new FanCurveProfile { ControlMode = FanControlMode.Max, Stages = FanCurveProfile.DefaultStages(5) };
        var balanced = new FanCurveProfile();
        var draft = turbo.Copy();
        Assert.AreEqual(FanControlMode.Max, draft.ControlMode);
        Assert.AreEqual(FanControlMode.Auto, balanced.ControlMode);
        draft.ControlMode = FanControlMode.Custom;
        Assert.AreEqual(FanControlMode.Max, turbo.ControlMode);
        Assert.AreEqual(2150, turbo.Stages[1].CpuTargetRpm);
    }

    [TestMethod]
    public void DecodeControlModePrefersSavedValue()
    {
        Assert.AreEqual(FanControlMode.Max, FanCurveStorage.DecodeControlMode(1, false, false, 0));
        Assert.AreEqual(FanControlMode.Custom, FanCurveStorage.DecodeControlMode(2, false, true, 0));
        Assert.AreEqual(FanControlMode.Auto, FanCurveStorage.DecodeControlMode(null, false, true, 1));
        Assert.AreEqual(FanControlMode.Max, FanCurveStorage.DecodeControlMode(null, true, true, 1));
    }

    // Points: (50 °C, 20 %), (60 °C, 60 %), (70 °C, 100 %); 10 % below the first point.
    private static FanCurveProfile TwoRampProfile(FanCurveInterpolation interpolation, int hysteresis = 3, int delay = 0) => new()
    {
        Interpolation = interpolation,
        HysteresisCelsius = hysteresis,
        DecreaseDelaySeconds = delay,
        CpuMaxRpm = 100, GpuMaxRpm = 100,
        Stages =
        [
            new FanStage { CpuRiseC = 50, GpuRiseC = 50, CpuTargetRpm = 10, GpuTargetRpm = 10, CpuMaximumRpm = 100, GpuMaximumRpm = 100 },
            new FanStage { CpuRiseC = 60, GpuRiseC = 60, CpuTargetRpm = 20, GpuTargetRpm = 20, CpuMaximumRpm = 100, GpuMaximumRpm = 100 },
            new FanStage { CpuRiseC = 70, GpuRiseC = 70, CpuTargetRpm = 60, GpuTargetRpm = 60, CpuMaximumRpm = 100, GpuMaximumRpm = 100 },
            new FanStage { CpuRiseC = 127, GpuRiseC = 127, CpuTargetRpm = 100, GpuTargetRpm = 100, CpuMaximumRpm = 100, GpuMaximumRpm = 100 },
        ]
    };

    [TestMethod]
    public void LinearCurveRampsBetweenPointsAndHoldsOutsideThem()
    {
        var stages = TwoRampProfile(FanCurveInterpolation.Linear).Stages;
        Assert.AreEqual(10, FanCurveFollower.LinearDuty(45, stages, false, out _));
        Assert.AreEqual(20, FanCurveFollower.LinearDuty(50, stages, false, out _));
        Assert.AreEqual(40, FanCurveFollower.LinearDuty(55, stages, false, out _));
        Assert.AreEqual(80, FanCurveFollower.LinearDuty(65, stages, false, out _));
        Assert.AreEqual(100, FanCurveFollower.LinearDuty(70, stages, false, out _));
        Assert.AreEqual(100, FanCurveFollower.LinearDuty(90, stages, false, out _));
    }

    [TestMethod]
    public void LinearCurveWaitsForTheHysteresisBeforeSlowingDown()
    {
        var follower = new FanCurveFollower();
        var profile = TwoRampProfile(FanCurveInterpolation.Linear, hysteresis: 3);
        Assert.AreEqual(80, follower.EvaluateProfile(65, 65, profile, 1).CpuPercent);
        Assert.AreEqual(80, follower.EvaluateProfile(63, 63, profile, 2).CpuPercent);
        Assert.AreEqual(68, follower.EvaluateProfile(63, 62, profile, 3).GpuPercent);
        Assert.AreEqual(88, follower.EvaluateProfile(67, 67, profile, 4).CpuPercent);
    }

    [TestMethod]
    public void SteppedCurveWithoutHysteresisDropsBelowTheTripOnly()
    {
        var follower = new FanCurveFollower();
        var profile = TwoRampProfile(FanCurveInterpolation.Stepped, hysteresis: 0);
        Assert.AreEqual(20, follower.EvaluateProfile(50, 50, profile, 1).CpuPercent);
        Assert.AreEqual(20, follower.EvaluateProfile(50, 50, profile, 2).CpuPercent);
        Assert.AreEqual(10, follower.EvaluateProfile(49, 49, profile, 3).CpuPercent);
    }

    [TestMethod]
    public void DecreaseDelayHoldsTheHigherRequestUntilItExpires()
    {
        var follower = new FanCurveFollower();
        var profile = TwoRampProfile(FanCurveInterpolation.Stepped, hysteresis: 0, delay: 5);
        Assert.AreEqual(100, follower.EvaluateProfile(75, 75, profile, 1_000).CpuPercent);
        Assert.AreEqual(100, follower.EvaluateProfile(55, 55, profile, 2_000).CpuPercent);
        Assert.AreEqual(100, follower.EvaluateProfile(55, 55, profile, 6_999).CpuPercent);
        Assert.AreEqual(20, follower.EvaluateProfile(55, 55, profile, 7_000).CpuPercent);
        Assert.AreEqual(100, follower.EvaluateProfile(75, 75, profile, 7_500).CpuPercent);
    }

    [TestMethod]
    public void CurveBehaviorIsClampedAndCopied()
    {
        var profile = TwoRampProfile(FanCurveInterpolation.Linear, hysteresis: 50, delay: 99);
        profile.Normalize(1);
        Assert.AreEqual(FanCurveProfile.MaxHysteresisCelsius, profile.HysteresisCelsius);
        Assert.AreEqual(FanCurveProfile.MaxDecreaseDelaySeconds, profile.DecreaseDelaySeconds);
        var copy = profile.Copy();
        Assert.AreEqual(FanCurveInterpolation.Linear, copy.Interpolation);
        Assert.AreEqual(profile.HysteresisCelsius, copy.HysteresisCelsius);
        Assert.AreEqual(profile.DecreaseDelaySeconds, copy.DecreaseDelaySeconds);
    }
}
