using System;
using System.Collections.Generic;

namespace PreySense.Mode;

public enum FanControlMode { Auto = 0, Max = 1, Custom = 2 }

/// <summary>Stepped holds each point's request until the next point; Linear ramps between points.</summary>
public enum FanCurveInterpolation { Stepped = 0, Linear = 1 }

public sealed class FanCurveProfile
{
    public const int StageCount = 12;
    public const int DefaultHysteresisCelsius = 3;
    public const int MaxHysteresisCelsius = 10;
    public const int MaxDecreaseDelaySeconds = 30;
    public static bool ValidTemperatures(int cpu, int gpu) => cpu is > 0 and <= 125;
    public static int CoolingTemperature(int cpu, int gpu) => gpu is > 0 and <= 125 ? Math.Max(cpu, gpu) : cpu;

    public int CpuMaxRpm { get; set; } = FanStage.CpuMaxRpm;
    public int GpuMaxRpm { get; set; } = FanStage.GpuMaxRpm;
    public FanControlMode ControlMode { get; set; } = FanControlMode.Auto;
    public bool UseSlider { get; set; }
    public int ManualCpuDutyPercent { get; set; } = 0;
    public int ManualGpuDutyPercent { get; set; } = 0;

    /// <summary>Independent CPU and GPU curves (1-12 points each, °C → %).</summary>
    public List<FanCurvePoint> CpuPoints { get; set; } = new();
    public List<FanCurvePoint> GpuPoints { get; set; } = new();
    /// <summary>Request below each fan's first point.</summary>
    public int CpuLeadInPercent { get; set; }
    public int GpuLeadInPercent { get; set; }

    public FanCurveInterpolation Interpolation { get; set; } = FanCurveInterpolation.Stepped;
    public int HysteresisCelsius { get; set; } = DefaultHysteresisCelsius;
    public int DecreaseDelaySeconds { get; set; }

    public List<FanCurvePoint> Points(bool gpu) => gpu ? GpuPoints : CpuPoints;
    public int LeadIn(bool gpu) => gpu ? GpuLeadInPercent : CpuLeadInPercent;
    public void SetLeadIn(bool gpu, int percent)
    {
        if (gpu) GpuLeadInPercent = percent;
        else CpuLeadInPercent = percent;
    }

    /// <summary>Request at a whole temperature for one fan (no hysteresis/delay): the steady-state curve.</summary>
    public int RequestAt(bool gpu, int temperature) =>
        FanCurveMath.RequestAt(Points(gpu), LeadIn(gpu), Interpolation, temperature);

    /// <summary>Replaces one fan's curve with a copy of the other fan's.</summary>
    public void CopyCurve(bool fromGpu)
    {
        var source = Points(fromGpu).ConvertAll(point => point.Copy());
        if (fromGpu) CpuPoints = source;
        else GpuPoints = source;
        SetLeadIn(!fromGpu, LeadIn(fromGpu));
    }

    /// <summary>Factory ZBJ-KQ EC 1.08 variant-0 stage tables (RPM targets, rise/fall °C).</summary>
    public static FanStage[] DefaultStages(byte mode) => mode switch
    {
        5 => Clone(Turbo),
        4 => Clone(Performance),
        0 or 6 => Clone(QuietEco),
        _ => Clone(Balanced)
    };

    /// <summary>
    /// New software curves retain the reference temperature ladder but request no
    /// additional cooling. The separate factory reference keeps original RPM targets.
    /// </summary>
    public static FanStage[] DefaultRequestStages(byte mode)
    {
        var stages = DefaultStages(mode);
        foreach (var stage in stages)
            stage.CpuTargetRpm = stage.GpuTargetRpm = 0;
        return stages;
    }

    /// <summary>
    /// New and reset curves: the mode's factory temperature ladder with no extra request (0%), so Custom starts
    /// exactly where the firmware's own curve is and every point is an opt-in boost.
    /// </summary>
    public static FanCurveProfile CreateDefault(byte mode)
    {
        var profile = new FanCurveProfile { ControlMode = FanControlMode.Auto };
        profile.ApplyDefaultCurves(mode);
        return profile;
    }

    public void ApplyDefaultCurves(byte mode)
    {
        var stages = DefaultRequestStages(mode);
        (CpuPoints, CpuLeadInPercent) = FanCurveMath.FromStages(stages, gpu: false);
        (GpuPoints, GpuLeadInPercent) = FanCurveMath.FromStages(stages, gpu: true);
    }

    /// <summary>Converts the previous shared-stage format (kept only for migrating saved curves).</summary>
    public void ApplyLegacyStages(IReadOnlyList<FanStage> stages)
    {
        (CpuPoints, CpuLeadInPercent) = FanCurveMath.FromStages(stages, gpu: false);
        (GpuPoints, GpuLeadInPercent) = FanCurveMath.FromStages(stages, gpu: true);
    }

    public FanCurveProfile Copy() => new()
    {
        CpuMaxRpm = CpuMaxRpm, GpuMaxRpm = GpuMaxRpm,
        ControlMode = ControlMode,
        UseSlider = UseSlider,
        ManualCpuDutyPercent = ManualCpuDutyPercent,
        ManualGpuDutyPercent = ManualGpuDutyPercent,
        Interpolation = Interpolation,
        HysteresisCelsius = HysteresisCelsius,
        DecreaseDelaySeconds = DecreaseDelaySeconds,
        CpuPoints = CpuPoints.ConvertAll(point => point.Copy()),
        GpuPoints = GpuPoints.ConvertAll(point => point.Copy()),
        CpuLeadInPercent = CpuLeadInPercent,
        GpuLeadInPercent = GpuLeadInPercent
    };

    public void Normalize() => Normalize(1);

    public void Normalize(byte mode)
    {
        if (!Enum.IsDefined(ControlMode)) ControlMode = FanControlMode.Auto;
        CpuMaxRpm = Math.Clamp(CpuMaxRpm, 1, ushort.MaxValue);
        GpuMaxRpm = Math.Clamp(GpuMaxRpm, 1, ushort.MaxValue);
        ManualCpuDutyPercent = Math.Clamp(ManualCpuDutyPercent, 0, 100);
        ManualGpuDutyPercent = Math.Clamp(ManualGpuDutyPercent, 0, 100);
        if (!Enum.IsDefined(Interpolation)) Interpolation = FanCurveInterpolation.Stepped;
        HysteresisCelsius = Math.Clamp(HysteresisCelsius, 0, MaxHysteresisCelsius);
        DecreaseDelaySeconds = Math.Clamp(DecreaseDelaySeconds, 0, MaxDecreaseDelaySeconds);
        int cpuLead = CpuLeadInPercent, gpuLead = GpuLeadInPercent;
        CpuPoints = FanCurveMath.Normalize(CpuPoints, ref cpuLead);
        GpuPoints = FanCurveMath.Normalize(GpuPoints, ref gpuLead);
        CpuLeadInPercent = cpuLead;
        GpuLeadInPercent = gpuLead;
        // Every fan keeps at least one point; an emptied curve falls back to the mode's default ladder.
        if (CpuPoints.Count == 0 || GpuPoints.Count == 0)
        {
            var defaults = CreateDefault(mode);
            if (CpuPoints.Count == 0) { CpuPoints = defaults.CpuPoints; CpuLeadInPercent = defaults.CpuLeadInPercent; }
            if (GpuPoints.Count == 0) { GpuPoints = defaults.GpuPoints; GpuLeadInPercent = defaults.GpuLeadInPercent; }
        }
    }

    private static FanStage[] Clone(FanStage[] source)
    {
        var copy = new FanStage[source.Length];
        for (int i = 0; i < source.Length; i++) copy[i] = source[i].Copy();
        return copy;
    }

    private static FanStage S(int cpuRise, int cpuFall, int gpuRise, int gpuFall, int cpuRpm, int gpuRpm) => new()
    {
        CpuRiseC = cpuRise, CpuFallC = cpuFall, GpuRiseC = gpuRise, GpuFallC = gpuFall,
        CpuTargetRpm = cpuRpm, GpuTargetRpm = gpuRpm
    };

    // Quiet and Eco share the same EC table.
    private static readonly FanStage[] QuietEco =
    [
        S(57, 0, 57, 0, 0, 0),
        S(64, 40, 62, 40, 1800, 1850),
        S(70, 56, 66, 56, 1970, 1980),
        S(76, 65, 71, 61, 2150, 2150),
        S(81, 71, 75, 65, 2350, 2350),
        S(127, 77, 80, 70, 2550, 2550),
        S(127, 127, 127, 74, 2850, 2850),
        S(127, 127, 127, 127, 2850, 2850),
        S(127, 127, 127, 127, 2850, 2850),
        S(127, 127, 127, 127, 2850, 2850),
        S(127, 127, 127, 127, 2850, 2850),
        S(127, 127, 127, 127, 6400, 6400),
    ];

    private static readonly FanStage[] Balanced =
    [
        S(56, 0, 50, 0, 0, 0),
        S(65, 40, 56, 40, 1800, 1850),
        S(72, 55, 62, 51, 1970, 1980),
        S(78, 64, 68, 57, 2350, 2350),
        S(84, 71, 73, 63, 2550, 2550),
        S(89, 77, 77, 69, 3180, 3170),
        S(127, 83, 127, 74, 3600, 3600),
        S(127, 127, 127, 127, 3600, 3600),
        S(127, 127, 127, 127, 3600, 3600),
        S(127, 127, 127, 127, 3600, 3600),
        S(127, 127, 127, 127, 3600, 3600),
        S(127, 127, 127, 127, 6400, 6400),
    ];

    private static readonly FanStage[] Performance =
    [
        S(50, 0, 50, 0, 0, 0),
        S(54, 40, 56, 40, 1970, 1980),
        S(60, 51, 61, 51, 2350, 2350),
        S(65, 55, 66, 57, 2550, 2550),
        S(70, 61, 71, 62, 3180, 3170),
        S(75, 66, 76, 67, 3900, 3900),
        S(127, 71, 127, 72, 4350, 4350),
        S(127, 127, 127, 127, 4350, 4350),
        S(127, 127, 127, 127, 4350, 4350),
        S(127, 127, 127, 127, 4350, 4350),
        S(127, 127, 127, 127, 4350, 4350),
        S(127, 127, 127, 127, 6400, 6400),
    ];

    private static readonly FanStage[] Turbo =
    [
        S(55, 0, 52, 0, 0, 0),
        S(60, 40, 55, 40, 2150, 2150),
        S(65, 56, 58, 53, 2350, 2350),
        S(70, 61, 61, 56, 2550, 2550),
        S(74, 66, 64, 59, 3180, 3170),
        S(78, 71, 67, 62, 3950, 3900),
        S(95, 75, 86, 65, 4950, 4950),
        S(127, 85, 127, 78, 5500, 5500),
        S(127, 127, 127, 127, 5500, 5500),
        S(127, 127, 127, 127, 5500, 5500),
        S(127, 127, 127, 127, 5500, 5500),
        S(127, 127, 127, 127, 6400, 6400),
    ];
}

public static class FanCurveStorage
{
    private static PreySense.Core.Configuration.ModeFanCurveConfig GetModeFanConfig(
        PreySense.Core.Configuration.PreySenseConfig cfg, byte mode) => mode switch
    {
        0 => cfg.Fans.Quiet,
        6 => cfg.Fans.Eco,
        4 => cfg.Fans.Performance,
        5 => cfg.Fans.Turbo,
        _ => cfg.Fans.Balanced
    };

    public static FanCurveProfile Load(byte mode)
    {
        var profile = FanCurveProfile.CreateDefault(mode);
        try
        {
            var cfg = PreySense.Core.Configuration.ConfigurationService.Instance.GetCurrent();
            var fanMode = GetModeFanConfig(cfg, mode);
            profile.CpuMaxRpm = cfg.Fans.CpuMaxRpm;
            profile.GpuMaxRpm = cfg.Fans.GpuMaxRpm;
            profile.ControlMode = (FanControlMode)Math.Clamp(fanMode.ControlMode, 0, 2);
            profile.UseSlider = fanMode.UseSlider;
            profile.ManualCpuDutyPercent = fanMode.ManualCpuDutyPercent;
            profile.ManualGpuDutyPercent = fanMode.ManualGpuDutyPercent;
            profile.Interpolation = (FanCurveInterpolation)fanMode.Interpolation;
            profile.HysteresisCelsius = fanMode.HysteresisCelsius;
            profile.DecreaseDelaySeconds = fanMode.DecreaseDelaySeconds;
            if (fanMode.CpuPoints is { Length: > 0 } || fanMode.GpuPoints is { Length: > 0 })
                fanMode.ApplyCurvesTo(profile);
            else if (fanMode.Stages is { Length: > 0 } stages)
                profile.ApplyLegacyStages(stages.Select(stage => stage?.ToFanStage(profile.CpuMaxRpm, profile.GpuMaxRpm) ?? new FanStage
                {
                    CpuRiseC = FanStage.DisabledTripCelsius,
                    GpuRiseC = FanStage.DisabledTripCelsius
                }).ToArray());
        }
        catch (Exception ex)
        {
            AppLogger.Log($"FanCurveProfile.Load(0x{mode:X2}) error: {ex.Message}");
        }
        profile.Normalize(mode);
        return profile;
    }

    public static FanControlMode DecodeControlMode(int? saved, bool legacyEnabled, bool legacyMax, int? legacyGlobalMode)
    {
        if (saved.HasValue)
            return saved.Value is >= 0 and <= 2 ? (FanControlMode)saved.Value : FanControlMode.Auto;
        if (legacyGlobalMode == 0 || !legacyEnabled) return FanControlMode.Auto;
        return legacyMax ? FanControlMode.Max : FanControlMode.Custom;
    }

    public static void Save(byte mode, FanCurveProfile profile)
    {
        var saved = profile.Copy();
        saved.Normalize(mode);
        PreySense.Core.Configuration.ConfigurationService.Instance.Update(cfg =>
        {
            var fanMode = GetModeFanConfig(cfg, mode);
            fanMode.ControlMode = (int)saved.ControlMode;
            fanMode.UseSlider = saved.UseSlider;
            fanMode.ManualCpuDutyPercent = saved.ManualCpuDutyPercent;
            fanMode.ManualGpuDutyPercent = saved.ManualGpuDutyPercent;
            fanMode.Interpolation = (int)saved.Interpolation;
            fanMode.HysteresisCelsius = saved.HysteresisCelsius;
            fanMode.DecreaseDelaySeconds = saved.DecreaseDelaySeconds;
            fanMode.StoreCurves(saved);
        });
    }
}
