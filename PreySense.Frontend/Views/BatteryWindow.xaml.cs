using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using PreySense.Battery;
using PreySense.Frontend.Services;

namespace PreySense.Frontend.Views
{
    /// <summary>Texts shown in the battery window for one reading.</summary>
    internal sealed record BatteryTexts(
        string Health, string HealthDetail, double HealthFraction,
        string Charge, string State, string Power, string Voltage, string? TimeRemaining, string Limit,
        string Design, string Full, string Wear, string Cycles, string? Temperature, string Model);

    /// <summary>
    /// Battery health and live state from Windows' battery driver (no firmware call). Reads every two seconds on a
    /// background thread, and only while the window is open.
    /// </summary>
    public partial class BatteryWindow : Window
    {
        private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(2) };
        private int _reading;

        public BatteryWindow()
        {
            InitializeComponent();
            _refresh.Tick += (_, _) => _ = RefreshAsync();
            Loaded += (_, _) => { _ = RefreshAsync(); _refresh.Start(); };
            Closed += (_, _) => _refresh.Stop();
        }

        private async Task RefreshAsync()
        {
            if (Interlocked.Exchange(ref _reading, 1) == 1) return;
            try
            {
                var details = await Task.Run(BatteryDetailsReader.Read);
                bool limit = PreySense.Core.Configuration.ConfigurationService.Instance.GetCurrent().Battery.ChargeLimitEnabled;
                Show(Format(details, limit));
            }
            finally { Volatile.Write(ref _reading, 0); }
        }

        internal void Show(BatteryTexts texts)
        {
            HealthText.Text = texts.Health;
            HealthDetailText.Text = texts.HealthDetail;
            HealthTrack.SizeChanged -= OnTrackSized;
            HealthTrack.SizeChanged += OnTrackSized;
            _healthFraction = texts.HealthFraction;
            HealthFill.Width = Math.Max(0, HealthTrack.ActualWidth * _healthFraction);
            ChargeText.Text = texts.Charge;
            StateText.Text = texts.State;
            PowerText.Text = texts.Power;
            VoltageText.Text = texts.Voltage;
            TimeRow.Visibility = texts.TimeRemaining is null ? Visibility.Collapsed : Visibility.Visible;
            TimeText.Text = texts.TimeRemaining ?? "—";
            LimitText.Text = texts.Limit;
            DesignText.Text = texts.Design;
            FullText.Text = texts.Full;
            WearText.Text = texts.Wear;
            CyclesText.Text = texts.Cycles;
            TemperatureRow.Visibility = texts.Temperature is null ? Visibility.Collapsed : Visibility.Visible;
            TemperatureText.Text = texts.Temperature ?? "—";
            ModelText.Text = texts.Model;
        }

        private double _healthFraction;
        private void OnTrackSized(object sender, SizeChangedEventArgs e) =>
            HealthFill.Width = Math.Max(0, e.NewSize.Width * _healthFraction);

        private static string T(string text) => LocalizationService.Translate(text);
        private static string Number(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
        private static string Wh(int? mwh) => mwh is int value ? Number(value / 1000.0, "0.0") + " Wh" : "—";

        internal static BatteryTexts Format(BatteryDetails? d, bool chargeLimitEnabled)
        {
            string limit = T(chargeLimitEnabled ? "On" : "Off") + (chargeLimitEnabled ? " · 80%" : " · 100%");
            if (d is null)
                return new("—", T("No battery found"), 0, "—", "—", "—", "—", null, limit, "—", "—", "—", "—", null, "—");

            string health = d.HealthPercent is double h ? Number(h, "0") + "%" : "—";
            string detail = d.FullChargeCapacityMwh is int full && d.DesignCapacityMwh is int design
                ? string.Format(CultureInfo.InvariantCulture, T("{0} of {1} Wh"), Number(full / 1000.0, "0.0"), Number(design / 1000.0, "0.0"))
                  + (d.CycleCount is int c ? " · " + string.Format(CultureInfo.InvariantCulture, T("{0} cycles"), c) : "")
                : "—";

            string charge = d.ChargePercent is double p
                ? Number(p, "0") + "% · " + Wh(d.RemainingCapacityMwh)
                : "—";
            string state = d.Charging ? T("Charging")
                : d.Discharging ? T("On battery")
                : d.PowerOnline && chargeLimitEnabled && d.ChargePercent is >= 78 ? T("Held at the charge limit")
                : d.PowerOnline ? T("Plugged in, not charging")
                : "—";
            string power = d.PowerWatts is double w ? BatteryPowerInterpreter.FormatSignedWatts(w) : "—";
            string voltage = d.VoltageMv is int mv ? Number(mv / 1000.0, "0.00") + " V" : "—";
            string? time = d.Discharging && d.EstimatedTimeRemaining is TimeSpan t
                ? string.Format(CultureInfo.InvariantCulture, "{0} h {1:00} min", (int)t.TotalHours, t.Minutes)
                : null;
            string wear = d.WearPercent is double wearPercent ? Number(wearPercent, "0.0") + "%" : "—";
            string cycles = d.CycleCount?.ToString(CultureInfo.InvariantCulture) ?? "—";
            string? temperature = d.TemperatureCelsius is double celsius ? Number(celsius, "0") + " °C" : null;
            string model = string.Join(" · ", new[] { d.DeviceName, d.Manufacturer, d.Chemistry == "LION" ? "Li-ion" : d.Chemistry }
                .Where(part => !string.IsNullOrWhiteSpace(part)));

            return new(health, detail, Math.Clamp((d.HealthPercent ?? 0) / 100.0, 0, 1), charge, state, power, voltage, time,
                limit, Wh(d.DesignCapacityMwh), Wh(d.FullChargeCapacityMwh), wear, cycles, temperature,
                model.Length > 0 ? model : "—");
        }
    }
}
