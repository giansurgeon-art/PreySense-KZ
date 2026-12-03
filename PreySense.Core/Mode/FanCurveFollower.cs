namespace PreySense.Mode;

/// <summary>
/// Follows a custom fan curve with temperature hysteresis and an optional decrease delay.
/// The request itself always comes from <see cref="FanCurveMath"/>, the same math the editor graph draws.
/// </summary>
public sealed class FanCurveFollower
{
    public const int CoolingHysteresisCelsius = FanCurveProfile.DefaultHysteresisCelsius;
    private const int MinimumDutyChange = 5;
    private const long MaxPendingDutyMs = 30_000;
    // Current point per fan: -1 = lead-in (below the first point).
    private int _cpuPoint = -1, _gpuPoint = -1;
    private int? _cpuEffectiveTemp, _gpuEffectiveTemp;
    private int? _cpuLastDuty, _gpuLastDuty;
    private long? _cpuDecreaseSinceMs, _gpuDecreaseSinceMs;
    private long? _cpuPendingDutySinceMs, _gpuPendingDutySinceMs;

    /// <summary>Diagnostics: 0 = lead-in, N = the Nth point is in effect.</summary>
    public int CpuStage => _cpuPoint + 1;
    public int GpuStage => _gpuPoint + 1;
    public int? CpuPendingStage => null;
    public int? GpuPendingStage => null;

    /// <summary>Evaluates a profile with its interpolation, hysteresis and decrease delay.</summary>
    public (int CpuPercent, int GpuPercent, int Stage) EvaluateProfile(
        int cpuTemp, int gpuTemp, FanCurveProfile profile, long nowMs = 0)
    {
        if (profile == null) return (0, 0, 0);
        int hysteresis = Math.Clamp(profile.HysteresisCelsius, 0, FanCurveProfile.MaxHysteresisCelsius);
        int delaySeconds = Math.Clamp(profile.DecreaseDelaySeconds, 0, FanCurveProfile.MaxDecreaseDelaySeconds);
        long now = nowMs > 0 ? nowMs : Environment.TickCount64;
        int cpu = Math.Clamp(cpuTemp, 0, 125);
        int gpu = Math.Clamp(GpuOrCpu(cpuTemp, gpuTemp), 0, 125);

        int cpuDuty = Follow(profile, gpu: false, cpu, hysteresis, ref _cpuPoint, ref _cpuEffectiveTemp);
        int gpuDuty = Follow(profile, gpu: true, gpu, hysteresis, ref _gpuPoint, ref _gpuEffectiveTemp);

        cpuDuty = DelayDecrease(cpuDuty, delaySeconds, now, ref _cpuLastDuty, ref _cpuDecreaseSinceMs);
        gpuDuty = DelayDecrease(gpuDuty, delaySeconds, now, ref _gpuLastDuty, ref _gpuDecreaseSinceMs);
        return (cpuDuty, gpuDuty, Math.Max(CpuStage, GpuStage));
    }

    /// <summary>Holds small changes independently for each fan until a later sample can send them.</summary>
    public (int CpuPercent, int GpuPercent) SelectDutyForWrite(
        int cpuRequested, int gpuRequested, int? cpuApplied, int? gpuApplied, long nowMs) =>
        (SelectDuty(cpuRequested, cpuApplied, nowMs, ref _cpuPendingDutySinceMs),
         SelectDuty(gpuRequested, gpuApplied, nowMs, ref _gpuPendingDutySinceMs));

    private static int SelectDuty(int requested, int? applied, long nowMs, ref long? pendingSinceMs)
    {
        if (applied is int last && requested != last && requested is > 0 and < 100
            && Math.Abs(requested - last) < MinimumDutyChange)
        {
            pendingSinceMs ??= nowMs;
            if (nowMs - pendingSinceMs.Value <= MaxPendingDutyMs)
                return last;
        }

        pendingSinceMs = null;
        return requested;
    }

    private static int Follow(FanCurveProfile profile, bool gpu, int temperature, int hysteresis,
        ref int current, ref int? effectiveTemp)
    {
        var points = profile.Points(gpu);
        int leadIn = profile.LeadIn(gpu);
        if (profile.Interpolation == FanCurveInterpolation.Linear)
        {
            // Ramp on an effective temperature that rises at once and only drops after falling by the hysteresis.
            int effective = UpdateEffectiveTemp(temperature, ref effectiveTemp, hysteresis);
            current = FanCurveMath.PointIndexAt(points, effective);
            return FanCurveMath.RequestAt(points, leadIn, FanCurveInterpolation.Linear, effective);
        }

        current = Math.Clamp(current, -1, points.Count - 1);
        while (current < points.Count - 1 && temperature >= points[current + 1].TemperatureC) current++;
        while (current >= 0 && Cooled(temperature, points[current].TemperatureC, hysteresis)) current--;
        return current < 0 ? Math.Clamp(leadIn, 0, 100) : points[current].DutyPercent;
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

    // With no hysteresis a point drops as soon as the temperature is below it, so it cannot flap at the trip.
    private static bool Cooled(int temperature, int pointCelsius, int hysteresis) =>
        hysteresis <= 0 ? temperature < pointCelsius : temperature <= pointCelsius - hysteresis;

    public void Reset()
    {
        _cpuPoint = _gpuPoint = -1;
        _cpuEffectiveTemp = _gpuEffectiveTemp = null;
        _cpuLastDuty = _gpuLastDuty = null;
        _cpuDecreaseSinceMs = _gpuDecreaseSinceMs = null;
        _cpuPendingDutySinceMs = _gpuPendingDutySinceMs = null;
    }
}
