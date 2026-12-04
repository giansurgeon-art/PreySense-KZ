using System.Globalization;
using System.Windows;
using PreySense.Core.Services;
using PreySense.Frontend.Services;

namespace PreySense.Frontend.Views
{
    /// <summary>Texts and bar positions for one power reading.</summary>
    internal sealed record PowerTexts(
        string CpuPower, string CpuLimits, double CpuFraction, double? CpuPl1Fraction, string CpuReason,
        string GpuPower, string GpuLimits, double GpuFraction, string GpuReason);

    /// <summary>
    /// Live CPU and GPU power against their limits, and what limits each right now. Reads ride the shared telemetry
    /// tick (RAPL, MCHBAR and MSR through the driver, NVML only while the dGPU is awake) and only while this window
    /// is open; there is no firmware call.
    /// </summary>
    public partial class PowerWindow : Window
    {
        private double _cpuFraction, _gpuFraction;
        private double? _cpuPl1Fraction;
        private bool _listening;

        public PowerWindow()
        {
            InitializeComponent();
            IsVisibleChanged += (_, _) => Listen(IsVisible);
            Closed += (_, _) => Listen(false);
            CpuTrack.SizeChanged += (_, _) => LayoutBars();
            GpuTrack.SizeChanged += (_, _) => LayoutBars();
        }

        private void Listen(bool on)
        {
            if (on == _listening) return;
            _listening = on;
            if (on) TelemetryCoordinator.SnapshotAvailable += OnSnapshot;
            else TelemetryCoordinator.SnapshotAvailable -= OnSnapshot;
            TelemetryCoordinator.SetDemand(TelemetryDemand.PowerWindow, on);
        }

        private void OnSnapshot(TelemetrySnapshot snapshot)
        {
            if (!snapshot.IsValid || snapshot.IsFanOnly) return;
            var texts = Format(snapshot);
            Dispatcher.BeginInvoke(() => { if (_listening) Show(texts); });
        }

        internal void Show(PowerTexts texts)
        {
            CpuPowerText.Text = texts.CpuPower;
            CpuLimitsText.Text = texts.CpuLimits;
            CpuReasonText.Text = texts.CpuReason;
            GpuPowerText.Text = texts.GpuPower;
            GpuLimitsText.Text = texts.GpuLimits;
            GpuReasonText.Text = texts.GpuReason;
            _cpuFraction = texts.CpuFraction;
            _gpuFraction = texts.GpuFraction;
            _cpuPl1Fraction = texts.CpuPl1Fraction;
            LayoutBars();
        }

        private void LayoutBars()
        {
            CpuFill.Width = Math.Max(0, CpuTrack.ActualWidth * _cpuFraction);
            GpuFill.Width = Math.Max(0, GpuTrack.ActualWidth * _gpuFraction);
            CpuPl1Marker.Visibility = _cpuPl1Fraction is null ? Visibility.Collapsed : Visibility.Visible;
            if (_cpuPl1Fraction is double pl1)
                CpuPl1Marker.Margin = new Thickness(Math.Max(0, CpuTrack.ActualWidth * pl1 - 1), -3, 0, -3);
        }

        private static string T(string text) => LocalizationService.Translate(text);
        private static string Watts(double watts) => watts.ToString("0", CultureInfo.InvariantCulture) + " W";

        internal static PowerTexts Format(TelemetrySnapshot s)
        {
            // CPU: scale ends at PL2 (or PL1), with a marker at PL1.
            string cpuPower = s.CpuPkgPowerWatts is float cpu ? Watts(cpu) : "—";
            int? pl1 = s.CpuPl1Watts, pl2 = s.CpuPl2Watts;
            double cpuScale = pl2 ?? pl1 ?? 0;
            string cpuLimits = (pl1, pl2) switch
            {
                (int a, int b) => $"PL1 {a} W · PL2 {b} W",
                (int a, null) => $"PL1 {a} W",
                _ => T("Limits unavailable")
            };
            double cpuFraction = cpuScale > 0 && s.CpuPkgPowerWatts is float c ? Math.Clamp(c / cpuScale, 0, 1) : 0;
            double? pl1Fraction = pl1 is int p1 && pl2 is int p2 && p2 > 0 ? Math.Clamp(p1 / (double)p2, 0, 1) : null;

            // GPU: nothing is read while the dGPU sleeps.
            bool gpuAwake = s.GpuPowerWatts is not null || s.GpuPowerLimitWatts is not null || s.GpuUsage is not null;
            string gpuPower = s.GpuPowerWatts is float gpu ? Watts(gpu) : gpuAwake ? "—" : "0 W";
            string gpuLimits = s.GpuPowerLimitWatts is float limit
                ? string.Format(CultureInfo.InvariantCulture, T("Limit {0}"), Watts(limit))
                : gpuAwake ? T("Limit unavailable") : T("GPU asleep");
            double gpuFraction = s.GpuPowerLimitWatts is float l && l > 0 && s.GpuPowerWatts is float g ? Math.Clamp(g / l, 0, 1) : 0;

            return new(cpuPower, cpuLimits, cpuFraction, pl1Fraction, CpuReason(s.CpuThrottleReasons),
                gpuPower, gpuLimits, gpuFraction, gpuAwake ? GpuReason(s.GpuThrottleReasons) : T("GPU asleep"));
        }

        /// <summary>Live IA32_PACKAGE_THERM_STATUS (0x1B1) bits in plain words.</summary>
        internal static string CpuReason(ulong? mask)
        {
            if (mask is not ulong m) return "—";
            var reasons = new List<string>();
            if ((m & 0x400) != 0) reasons.Add(T("Power limit"));
            if ((m & (0x001 | 0x040 | 0x100)) != 0) reasons.Add(T("Temperature"));
            if ((m & 0x004) != 0) reasons.Add("PROCHOT");
            if ((m & 0x010) != 0) reasons.Add(T("Critical temperature"));
            return reasons.Count > 0 ? string.Join(" · ", reasons) : T("Nothing");
        }

        /// <summary>NVML clock-event reasons in plain words (idle is not a limit).</summary>
        internal static string GpuReason(ulong? mask)
        {
            if (mask is not ulong m) return "—";
            var reasons = new List<string>();
            if ((m & 0x004) != 0) reasons.Add(T("Power limit"));
            if ((m & (0x020 | 0x040)) != 0) reasons.Add(T("Temperature"));
            if ((m & 0x080) != 0) reasons.Add(T("Power brake"));
            if ((m & 0x008) != 0) reasons.Add(T("Hardware slowdown"));
            if ((m & 0x400) != 0) reasons.Add(T("Voltage"));
            if (reasons.Count > 0) return string.Join(" · ", reasons);
            return (m & 0x001) != 0 ? T("Idle") : T("Nothing");
        }
    }
}
