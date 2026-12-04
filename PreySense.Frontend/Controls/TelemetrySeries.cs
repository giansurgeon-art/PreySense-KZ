using System.Diagnostics;

namespace PreySense.Frontend.Controls
{
    /// <summary>One reading of a component: temperature (°C) and usage (%), either may be missing.</summary>
    public readonly record struct TelemetryPoint(double Seconds, double? Temperature, double? Usage);

    /// <summary>
    /// The last minute of one component's readings, oldest first, timestamped on a monotonic clock in seconds.
    /// Appended on the UI thread by the view model and drawn by <see cref="TelemetryGraph"/>.
    /// </summary>
    public sealed class TelemetrySeries
    {
        public const double WindowSeconds = 60;
        private readonly List<TelemetryPoint> _points = new();

        /// <summary>Raised after a reading is added or the series is cleared.</summary>
        public event Action? Changed;

        public IReadOnlyList<TelemetryPoint> Points => _points;

        /// <summary>Seconds on the clock the series uses (Stopwatch based).</summary>
        public static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        public void Add(double? temperature, double? usage) => Add(Now, temperature, usage);

        public void Add(double seconds, double? temperature, double? usage)
        {
            _points.Add(new TelemetryPoint(seconds, temperature, usage));
            // Keep one point older than the window so the line enters from the left edge.
            while (_points.Count > 2 && _points[1].Seconds < seconds - WindowSeconds - 2)
                _points.RemoveAt(0);
            Changed?.Invoke();
        }

        public void Clear()
        {
            if (_points.Count == 0) return;
            _points.Clear();
            Changed?.Invoke();
        }
    }
}
