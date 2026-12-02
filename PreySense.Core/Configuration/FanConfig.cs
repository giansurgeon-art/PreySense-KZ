using System;
using System.Linq;
using System.Text.Json.Serialization;
using PreySense.Mode;

namespace PreySense.Core.Configuration
{
    public sealed class FanConfig
    {
        /// <summary>CPU fan RPM corresponding to 100% duty; configurable per laptop.</summary>
        [JsonPropertyOrder(7)]
        public bool UseSlider { get; set; }

        public int CpuMaxRpm { get; set; } = 6400;

        /// <summary>GPU fan RPM corresponding to 100% duty; configurable per laptop.</summary>
        [JsonPropertyOrder(8)]
        public int GpuMaxRpm { get; set; } = 6400;

        [JsonPropertyOrder(2)]
        public ModeFanCurveConfig Quiet { get; set; } = ModeFanCurveConfig.CreateDefaultQuiet();
        [JsonPropertyOrder(3)]
        public ModeFanCurveConfig Eco { get; set; } = ModeFanCurveConfig.CreateDefaultEco();
        [JsonPropertyOrder(4)]
        public ModeFanCurveConfig Balanced { get; set; } = ModeFanCurveConfig.CreateDefaultBalanced();
        [JsonPropertyOrder(5)]
        public ModeFanCurveConfig Performance { get; set; } = ModeFanCurveConfig.CreateDefaultPerformance();
        [JsonPropertyOrder(6)]
        public ModeFanCurveConfig Turbo { get; set; } = ModeFanCurveConfig.CreateDefaultTurbo();

        public FanConfig Clone() => new()
        {
            UseSlider = UseSlider,
            CpuMaxRpm = CpuMaxRpm,
            GpuMaxRpm = GpuMaxRpm,
            Quiet = Quiet?.Clone()!,
            Eco = Eco?.Clone()!,
            Balanced = Balanced?.Clone()!,
            Performance = Performance?.Clone()!,
            Turbo = Turbo?.Clone()!
        };
    }

    /// <summary>Persisted curve point: from <see cref="TempC"/> up, request <see cref="DutyPercent"/>.</summary>
    public sealed class FanPointConfig
    {
        public int TempC { get; set; }
        public int DutyPercent { get; set; }

        public FanPointConfig() { }
        public FanPointConfig(FanCurvePoint point) { TempC = point.TemperatureC; DutyPercent = point.DutyPercent; }
        public FanCurvePoint ToPoint() => new(TempC, DutyPercent);
        public FanPointConfig Clone() => (FanPointConfig)MemberwiseClone();
    }

    /// <summary>Legacy shared fan stage (CPU/GPU trip °C and duties). Read only to migrate older configs.</summary>
    public sealed class FanStageConfig
    {
        public int? CpuTempC { get; set; }
        public int? GpuTempC { get; set; }
        public int? CpuDutyPercent { get; set; }
        public int? GpuDutyPercent { get; set; }

        // Legacy fields — read for migration only; omitted when writing defaults (0).
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int? DutyPercent { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int CpuRiseC { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int CpuFallC { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int GpuRiseC { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int GpuFallC { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int CpuTargetRpm { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int GpuTargetRpm { get; set; }

        public FanStageConfig() { }

        public FanStageConfig Clone() => (FanStageConfig)MemberwiseClone();

        public FanStageConfig(FanStage stage)
        {
            CpuTempC = stage.CpuRiseC;
            GpuTempC = stage.GpuRiseC;
            CpuDutyPercent = stage.CpuDutyPercent;
            GpuDutyPercent = stage.GpuDutyPercent;
        }

        public FanStage ToFanStage(int cpuMaxRpm = FanStage.CpuMaxRpm, int gpuMaxRpm = FanStage.GpuMaxRpm)
        {
            cpuMaxRpm = Math.Clamp(cpuMaxRpm, 1, ushort.MaxValue);
            gpuMaxRpm = Math.Clamp(gpuMaxRpm, 1, ushort.MaxValue);
            int cpuTemp = CpuTempC ?? (CpuRiseC != 0 ? CpuRiseC : FanStage.DisabledTripCelsius);
            int gpuTemp = GpuTempC ?? (GpuRiseC != 0 ? GpuRiseC : FanStage.DisabledTripCelsius);
            int cpuDuty = CpuDutyPercent
                ?? DutyPercent
                ?? FanStage.RpmToDuty(CpuTargetRpm, cpuMaxRpm);
            int gpuDuty = GpuDutyPercent
                ?? DutyPercent
                ?? FanStage.RpmToDuty(GpuTargetRpm, gpuMaxRpm);

            var stage = new FanStage
            {
                CpuRiseC = cpuTemp, GpuRiseC = gpuTemp,
                CpuMaximumRpm = cpuMaxRpm, GpuMaximumRpm = gpuMaxRpm
            };
            stage.SetDuty(gpu: false, cpuDuty);
            stage.SetDuty(gpu: true, gpuDuty);
            stage.Normalize();
            return stage;
        }
    }

    public sealed class ModeFanCurveConfig
    {
        /// <summary>Fan control mode: 0 = Auto, 1 = Max, 2 = Custom.</summary>
        public int ControlMode { get; set; } = 0;

        public bool UseSlider { get; set; }

        public int ManualCpuDutyPercent { get; set; } = 0;

        public int ManualGpuDutyPercent { get; set; } = 0;

        /// <summary>Custom curve shape: 0 = Stepped (factory-style plateaus), 1 = Linear between points.</summary>
        public int Interpolation { get; set; } = 0;

        /// <summary>Degrees the temperature must fall before the fan request drops (0-10 °C).</summary>
        public int HysteresisCelsius { get; set; } = FanCurveProfile.DefaultHysteresisCelsius;

        /// <summary>Seconds a lower fan request must persist before it is applied (0-30 s).</summary>
        public int DecreaseDelaySeconds { get; set; } = 0;

        /// <summary>CPU fan curve points (°C ascending, 1-12).</summary>
        public FanPointConfig[]? CpuPoints { get; set; }
        /// <summary>GPU fan curve points (°C ascending, 1-12).</summary>
        public FanPointConfig[]? GpuPoints { get; set; }
        /// <summary>CPU request below the first point.</summary>
        public int CpuLeadInPercent { get; set; }
        /// <summary>GPU request below the first point.</summary>
        public int GpuLeadInPercent { get; set; }

        private FanStageConfig[]? _stages;

        /// <summary>
        /// Legacy shared stages. Read when no points are saved yet, converted to points, and no longer written.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public FanStageConfig[]? Stages
        {
            get => _stages;
            set
            {
                if (value is not { Length: > 0 }) { _stages = value; return; }
                int count = Math.Min(value.Length, FanCurveProfile.StageCount);
                for (int i = 0; i < count - 1; i++)
                {
                    var stage = value[i]?.ToFanStage();
                    if (stage is not null && !stage.HasActiveRise(false) && !stage.HasActiveRise(true))
                    {
                        count = i + 1;
                        break;
                    }
                }
                _stages = value.Length == count ? value : value[..count];
            }
        }

        public static ModeFanCurveConfig CreateDefaultQuiet() => FromProfile(FanCurveProfile.CreateDefault(0));
        public static ModeFanCurveConfig CreateDefaultEco() => FromProfile(FanCurveProfile.CreateDefault(6));
        public static ModeFanCurveConfig CreateDefaultBalanced() => FromProfile(FanCurveProfile.CreateDefault(1));
        public static ModeFanCurveConfig CreateDefaultPerformance() => FromProfile(FanCurveProfile.CreateDefault(4));
        public static ModeFanCurveConfig CreateDefaultTurbo() => FromProfile(FanCurveProfile.CreateDefault(5));

        private static ModeFanCurveConfig FromProfile(FanCurveProfile profile) => new()
        {
            ControlMode = (int)profile.ControlMode,
            UseSlider = profile.UseSlider,
            ManualCpuDutyPercent = profile.ManualCpuDutyPercent,
            ManualGpuDutyPercent = profile.ManualGpuDutyPercent,
            Interpolation = (int)profile.Interpolation,
            HysteresisCelsius = profile.HysteresisCelsius,
            DecreaseDelaySeconds = profile.DecreaseDelaySeconds,
            CpuPoints = profile.CpuPoints.Select(point => new FanPointConfig(point)).ToArray(),
            GpuPoints = profile.GpuPoints.Select(point => new FanPointConfig(point)).ToArray(),
            CpuLeadInPercent = profile.CpuLeadInPercent,
            GpuLeadInPercent = profile.GpuLeadInPercent
        };

        /// <summary>Writes a profile's curves and drops the legacy stages.</summary>
        public void StoreCurves(FanCurveProfile profile)
        {
            CpuPoints = profile.CpuPoints.Select(point => new FanPointConfig(point)).ToArray();
            GpuPoints = profile.GpuPoints.Select(point => new FanPointConfig(point)).ToArray();
            CpuLeadInPercent = profile.CpuLeadInPercent;
            GpuLeadInPercent = profile.GpuLeadInPercent;
            _stages = null;
        }

        /// <summary>Reads saved curves into a profile (a missing fan keeps the profile's default).</summary>
        public void ApplyCurvesTo(FanCurveProfile profile)
        {
            if (CpuPoints is { Length: > 0 } cpu)
            {
                profile.CpuPoints = cpu.Where(point => point != null).Select(point => point.ToPoint()).ToList();
                profile.CpuLeadInPercent = CpuLeadInPercent;
            }
            if (GpuPoints is { Length: > 0 } gpu)
            {
                profile.GpuPoints = gpu.Where(point => point != null).Select(point => point.ToPoint()).ToList();
                profile.GpuLeadInPercent = GpuLeadInPercent;
            }
        }

        public ModeFanCurveConfig Clone() => new()
        {
            ControlMode = ControlMode,
            UseSlider = UseSlider,
            ManualCpuDutyPercent = ManualCpuDutyPercent,
            ManualGpuDutyPercent = ManualGpuDutyPercent,
            Interpolation = Interpolation,
            HysteresisCelsius = HysteresisCelsius,
            DecreaseDelaySeconds = DecreaseDelaySeconds,
            CpuPoints = CpuPoints?.Select(point => point?.Clone()!).ToArray(),
            GpuPoints = GpuPoints?.Select(point => point?.Clone()!).ToArray(),
            CpuLeadInPercent = CpuLeadInPercent,
            GpuLeadInPercent = GpuLeadInPercent,
            _stages = _stages?.Select(s => s?.Clone()!).ToArray()
        };
    }
}
