namespace PreySense.Mode;

/// <summary>
/// Follows a custom fan curve: increases apply immediately; decreases wait for the temperature to fall by
/// the hysteresis and, optionally, for the lower request to persist for the decrease delay. No timer or keepalive.
/// </summary>
public sealed class FanCurveFollower
{
    public const int CoolingHysteresisCelsius = FanCurveProfile.DefaultHysteresisCelsius;
    private int _cpuStage, _gpuStage;
    private int? _cpuEffectiveTemp, _gpuEffectiveTemp;
    private int? _cpuLastDuty, _gpuLastDuty;
    private long? _cpuDecreaseSinceMs, _gpuDecreaseSinceMs;
    public int CpuStage => _cpuStage;
    public int GpuStage => _gpuStage;
    public int? CpuPendingStage => null;
    public int? GpuPendingStage => null;

    /// <summary>Stepped evaluation with the default hysteresis and no decrease delay.</summary>
    public (int CpuPercent, int GpuPercent, int Stage) Evaluate(
        int cpuTemp, int gpuTemp, FanStage[] stages, int delaySeconds = 0, long nowMs = 0)
    {
        if (stages == null || stages.Length == 0) return (0, 0, 0);
        _cpuStage = Follow(cpuTemp, stages, false, _cpuStage, CoolingHysteresisCelsius);
        _gpuStage = Follow(GpuOrCpu(cpuTemp, gpuTemp), stages, true, _gpuStage, CoolingHysteresisCelsius);
        return (stages[_cpuStage].CpuDutyPercent, stages[_gpuStage].GpuDutyPercent, Math.Max(_cpuStage, _gpuStage));
    }

    /// <summary>Evaluates a profile with its interpolation, hysteresis and decrease delay.</summary>
    public (int CpuPercent, int GpuPercent, int Stage) EvaluateProfile(
        int cpuTemp, int gpuTemp, FanCurveProfile profile, long nowMs = 0)
    {
        var stages = profile?.Stages;
        if (stages == null || stages.Length == 0) return (0, 0, 0);
        int hysteresis = Math.Clamp(profile!.HysteresisCelsius, 0, FanCurveProfile.MaxHysteresisCelsius);
        int delaySeconds = Math.Clamp(profile.DecreaseDelaySeconds, 0, FanCurveProfile.MaxDecreaseDelaySeconds);
        long now = nowMs > 0 ? nowMs : Environment.TickCount64;
        int cpu = Math.Clamp(cpuTemp, 0, 125);
        int gpu = Math.Clamp(GpuOrCpu(cpuTemp, gpuTemp), 0, 125);

        int cpuDuty, gpuDuty;
        if (profile.Interpolation == FanCurveInterpolation.Linear)
        {
            int cpuEffective = UpdateEffectiveTemp(cpu, ref _cpuEffectiveTemp, hysteresis);
            int gpuEffective = UpdateEffectiveTemp(gpu, ref _gpuEffectiveTemp, hysteresis);
            cpuDuty = LinearDuty(cpuEffective, stages, false, out _cpuStage);
            gpuDuty = LinearDuty(gpuEffective, stages, true, out _gpuStage);
        }
        else
        {
            _cpuStage = Follow(cpu, stages, false, _cpuStage, hysteresis);
            _gpuStage = Follow(gpu, stages, true, _gpuStage, hysteresis);
            cpuDuty = stages[_cpuStage].CpuDutyPercent;
            gpuDuty = stages[_gpuStage].GpuDutyPercent;
        }

        cpuDuty = DelayDecrease(cpuDuty, delaySeconds, now, ref _cpuLastDuty, ref _cpuDecreaseSinceMs);
        gpuDuty = DelayDecrease(gpuDuty, delaySeconds, now, ref _gpuLastDuty, ref _gpuDecreaseSinceMs);
        return (cpuDuty, gpuDuty, Math.Max(_cpuStage, _gpuStage));
    }

    /// <summary>
    /// Duty at a steady temperature on the linear curve. Points are (previous stage's rise, stage duty), the
    /// same points the editor draws; below the first point the first stage's duty holds, past the last it plateaus.
    /// </summary>
    public static int LinearDuty(int temperature, FanStage[] stages, bool gpu, out int stage)
    {
        stage = 0;
        int previousTemp = 0, previousDuty = stages[0].DutyPercent(gpu);
        for (int i = 1; i < stages.Length && stages[i - 1].HasActiveRise(gpu); i++)
        {
            int pointTemp = stages[i - 1].RiseCelsius(gpu);
            int pointDuty = stages[i].DutyPercent(gpu);
            if (temperature < pointTemp)
            {
                // Below the first point the lead-in holds; between points the request ramps.
                if (i == 1 || pointTemp <= previousTemp) return previousDuty;
                double fraction = (temperature - previousTemp) / (double)(pointTemp - previousTemp);
                return Math.Clamp((int)Math.Round(previousDuty + (pointDuty - previousDuty) * fraction,
                    MidpointRounding.AwayFromZero), 0, 100);
            }
            stage = i;
            previousTemp = pointTemp;
            previousDuty = pointDuty;
        }
        return previousDuty;
    }

    private static int GpuOrCpu(int cpuTemp, int gpuTemp) => gpuTemp is > 0 and <= 125 ? gpuTemp : cpuTemp;

    private static int UpdateEffectiveTemp(int temperature, ref int? effective, int hysteresis)
    {
        if (!effective.HasValue || temperature > effective.Value || temperature <= effective.Value - hysteresis)
            effective = temperature;
        return effective.Value;
    }

    private static int DelayDecrease(int duty, int delaySeconds, long nowMs, ref int? lastDuty, ref long? decreaseSinceMs)
    {
        if (!lastDuty.HasValue || duty >= lastDuty.Value || delaySeconds <= 0)
        {
            lastDuty = duty;
            decreaseSinceMs = null;
            return duty;
        }
        decreaseSinceMs ??= nowMs;
        if (nowMs - decreaseSinceMs.Value < delaySeconds * 1000L)
            return lastDuty.Value;
        lastDuty = duty;
        decreaseSinceMs = null;
        return duty;
    }

    private static bool Reached(int temperature, int rise) => rise < FanStage.DisabledTripCelsius && temperature >= rise;
    // With no hysteresis the stage drops as soon as the temperature is below its trip, so it cannot flap at the trip.
    private static bool Cooled(int temperature, int rise, int hysteresis) =>
        rise >= FanStage.DisabledTripCelsius || (hysteresis <= 0 ? temperature < rise : temperature <= rise - hysteresis);
    private static int Follow(int temperature, FanStage[] stages, bool gpu, int current, int hysteresis)
    {
        int stage = Math.Clamp(current, 0, stages.Length - 1);
        int Rise(int index) => stages[index].RiseCelsius(gpu);
        while (stage < stages.Length - 1 && Reached(temperature, Rise(stage))) stage++;
        while (stage > 0 && Cooled(temperature, Rise(stage - 1), hysteresis)) stage--;
        return stage;
    }

    public void Reset()
    {
        _cpuStage = _gpuStage = 0;
        _cpuEffectiveTemp = _gpuEffectiveTemp = null;
        _cpuLastDuty = _gpuLastDuty = null;
        _cpuDecreaseSinceMs = _gpuDecreaseSinceMs = null;
    }
}
