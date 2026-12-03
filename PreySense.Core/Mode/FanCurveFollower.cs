namespace PreySense.Mode;

/// <summary>
/// Follows a custom fan curve with temperature hysteresis and an optional decrease delay.
/// The request itself always comes from <see cref="FanCurveMath"/>, the same math the editor graph draws.
/// </summary>
public sealed class FanCurveFollower
{
    public const int CoolingHysteresisCelsius = FanCurveProfile.DefaultHysteresisCelsius;
    // Every fan write is a firmware SMI that freezes all cores for ~15 ms (audio crackles), so idle wobble is
    // batched: changes under this size, and all decreases, wait for the write interval below.
    private const int MinimumDutyChange = 10;
    private const long MinimumWriteIntervalMs = 60_000;
    // Current point per fan: -1 = lead-in (below the first point).
    private int _cpuPoint = -1, _gpuPoint = -1;
    private int? _cpuEffectiveTemp, _gpuEffectiveTemp;
    private int? _cpuLastDuty, _gpuLastDuty;
    private long? _cpuDecreaseSinceMs, _gpuDecreaseSinceMs;
    private long? _cpuPendingDutySinceMs, _gpuPendingDutySinceMs;
    private long? _lastWriteMs;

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

    /// <summary>
    /// Decides what to send to the firmware. Both fans go out in one call, so a write always carries both
    /// current requests. Rises of at least <see cref="MinimumDutyChange"/> points and 100 % are sent at once.
    /// Everything else waits until <see cref="MinimumWriteIntervalMs"/> has passed since the last write, and then
    /// goes out when it is large, reaches 0 %, or has been pending for that same interval.
    /// </summary>
    public (int CpuPercent, int GpuPercent) SelectDutyForWrite(
        int cpuRequested, int gpuRequested, int? cpuApplied, int? gpuApplied, long nowMs)
    {
        if (cpuApplied is not int cpuLast || gpuApplied is not int gpuLast)
            return Write(cpuRequested, gpuRequested, nowMs);

        TrackPending(cpuRequested, cpuLast, nowMs, ref _cpuPendingDutySinceMs);
        TrackPending(gpuRequested, gpuLast, nowMs, ref _gpuPendingDutySinceMs);
        if (cpuRequested == cpuLast && gpuRequested == gpuLast) return (cpuLast, gpuLast);

        if (Urgent(cpuRequested, cpuLast) || Urgent(gpuRequested, gpuLast))
            return Write(cpuRequested, gpuRequested, nowMs);

        bool intervalElapsed = _lastWriteMs is not long last || nowMs - last >= MinimumWriteIntervalMs;
        bool worthSending = Significant(cpuRequested, cpuLast) || Significant(gpuRequested, gpuLast)
            || PendingLong(_cpuPendingDutySinceMs, nowMs) || PendingLong(_gpuPendingDutySinceMs, nowMs);
        return intervalElapsed && worthSending
            ? Write(cpuRequested, gpuRequested, nowMs)
            : (cpuLast, gpuLast);
    }

    private (int, int) Write(int cpu, int gpu, long nowMs)
    {
        _lastWriteMs = nowMs;
        _cpuPendingDutySinceMs = _gpuPendingDutySinceMs = null;
        return (cpu, gpu);
    }

    private static void TrackPending(int requested, int applied, long nowMs, ref long? pendingSinceMs)
    {
        if (requested == applied) pendingSinceMs = null;
        else pendingSinceMs ??= nowMs;
    }

    private static bool Urgent(int requested, int applied) =>
        requested != applied && (requested == 100 || requested - applied >= MinimumDutyChange);

    private static bool Significant(int requested, int applied) =>
        requested != applied && (requested == 0 || Math.Abs(requested - applied) >= MinimumDutyChange);

    private static bool PendingLong(long? pendingSinceMs, long nowMs) =>
        pendingSinceMs is long since && nowMs - since >= MinimumWriteIntervalMs;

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
        _lastWriteMs = null;
    }
}
