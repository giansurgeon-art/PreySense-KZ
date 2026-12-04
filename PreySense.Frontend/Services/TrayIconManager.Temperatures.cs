using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using PreySense.Core.Services;

namespace PreySense.Frontend.Services
{
    /// <summary>
    /// CPU and GPU temperature icons next to the main PreySense icon. They share its window, callback message and
    /// context menu, and redraw only when the reading or the taskbar theme changes. Readings come from the telemetry
    /// tick (EC temperatures, no Acer WMI call); with the dGPU asleep the GPU reading falls back to the EC.
    /// </summary>
    public sealed partial class TrayIconManager
    {
        private const uint CpuTemperatureIconId = 1002;
        private const uint GpuTemperatureIconId = 1003;
        private const int SM_CXSMICON = 49;

        [DllImport("user32.dll")]
        private static extern int GetSystemMetricsForDpi(int index, uint dpi);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        private sealed class TemperatureIcon(uint id, TrayTemperatureSource source)
        {
            public readonly uint Id = id;
            public readonly TrayTemperatureSource Source = source;
            public NOTIFYICONDATA Nid;
            public IntPtr HIcon;
            public bool Created;
            public string? RenderedKey;
            public int? Celsius;
        }

        private TemperatureIcon? _cpuIcon, _gpuIcon;
        private Func<int?>? _gpuTemperatureFallback;
        private int _trayIconDemand;

        /// <summary>Raised when the user changes which temperature icons to show.</summary>
        public static event Action? TemperatureIconSettingsChanged;
        public static void NotifyTemperatureIconSettingsChanged() => TemperatureIconSettingsChanged?.Invoke();

        /// <summary>Shows or hides the CPU and GPU icons. Call on the UI thread.</summary>
        public void SetTemperatureIcons(bool cpu, bool gpu, Func<int?>? gpuTemperatureFallback = null)
        {
            if (_disposed) return;
            _gpuTemperatureFallback = gpuTemperatureFallback ?? _gpuTemperatureFallback;
            // The shell puts the newest icon on the left: add GPU first so the taskbar reads CPU, GPU, PreySense.
            _gpuIcon = Toggle(_gpuIcon, gpu, GpuTemperatureIconId, TrayTemperatureSource.Gpu);
            _cpuIcon = Toggle(_cpuIcon, cpu, CpuTemperatureIconId, TrayTemperatureSource.Cpu);

            bool demand = _cpuIcon != null || _gpuIcon != null;
            if (Interlocked.Exchange(ref _trayIconDemand, demand ? 1 : 0) != (demand ? 1 : 0))
                TelemetryCoordinator.SetDemand(TelemetryDemand.TrayIcons, demand);
        }

        private TemperatureIcon? Toggle(TemperatureIcon? icon, bool show, uint id, TrayTemperatureSource source)
        {
            if (show && icon == null)
            {
                icon = new TemperatureIcon(id, source);
                Render(icon);
                AddTemperatureIcon(icon);
                return icon;
            }
            if (!show && icon != null)
            {
                DeleteTemperatureIcon(icon);
                return null;
            }
            return icon;
        }

        private void OnTemperatureSnapshot(TelemetrySnapshot snapshot)
        {
            if (_disposed || Volatile.Read(ref _trayIconDemand) == 0 || !snapshot.IsValid) return;
            int? cpu = snapshot.CpuTemp is > 0 ? snapshot.CpuTemp : null;
            int? gpu = snapshot.GpuTemp is > 0 ? snapshot.GpuTemp : null;
            if (gpu == null && _gpuIcon != null)
            {
                try { gpu = _gpuTemperatureFallback?.Invoke(); }
                catch (Exception ex) { PreySense.AppLogger.Error($"Tray GPU temperature fallback failed: {ex.Message}"); }
            }
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (_disposed) return;
                if (cpu != null && _cpuIcon != null) Update(_cpuIcon, cpu);
                if (gpu != null && _gpuIcon != null) Update(_gpuIcon, gpu);
            });
        }

        private void Update(TemperatureIcon icon, int? celsius)
        {
            icon.Celsius = celsius;
            if (!Render(icon)) return;
            lock (_nidLock)
            {
                if (!icon.Created) return;
                icon.Nid.hIcon = icon.HIcon;
                icon.Nid.szTip = Tooltip(icon);
                Shell_NotifyIcon(NIM_MODIFY, ref icon.Nid);
            }
        }

        /// <summary>Redraws the icon when its reading, size or the taskbar theme changed. True when it changed.</summary>
        private static bool Render(TemperatureIcon icon)
        {
            int size = IconSize();
            bool light = TrayTemperatureIcon.TaskbarUsesLightTheme();
            string key = string.Create(CultureInfo.InvariantCulture, $"{icon.Celsius}|{size}|{light}");
            if (key == icon.RenderedKey) return false;
            IntPtr hIcon = TrayTemperatureIcon.CreateIcon(
                TrayTemperatureIcon.RenderPixels(icon.Source, icon.Celsius, size, light), size);
            if (hIcon == IntPtr.Zero) return false;
            IntPtr old = icon.HIcon;
            icon.HIcon = hIcon;
            icon.RenderedKey = key;
            if (old != IntPtr.Zero) DestroyIcon(old);
            return true;
        }

        private static int IconSize()
        {
            try
            {
                int size = GetSystemMetricsForDpi(SM_CXSMICON, GetDpiForSystem());
                return size is >= 16 and <= 64 ? size : 16;
            }
            catch (EntryPointNotFoundException) { return 16; }
        }

        internal static string Tooltip(TrayTemperatureSource source, int? celsius) =>
            (source == TrayTemperatureSource.Cpu ? "CPU" : "GPU") + " " +
            (celsius is int value ? value.ToString(CultureInfo.InvariantCulture) + " °C" : "—") + " · PreySense";

        private static string Tooltip(TemperatureIcon icon) => Tooltip(icon.Source, icon.Celsius);

        private void AddTemperatureIcon(TemperatureIcon icon)
        {
            lock (_nidLock)
            {
                icon.Nid = new NOTIFYICONDATA
                {
                    cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
                    hWnd = _hWnd,
                    uID = (int)icon.Id,
                    uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP,
                    uCallbackMessage = WM_TRAY_CALLBACK,
                    hIcon = icon.HIcon,
                    szTip = Tooltip(icon)
                };
                icon.Created = Shell_NotifyIcon(NIM_ADD, ref icon.Nid);
                if (icon.Created)
                {
                    icon.Nid.uTimeoutOrVersion = NOTIFYICON_VERSION_4;
                    Shell_NotifyIcon(NIM_SETVERSION, ref icon.Nid);
                }
            }
        }

        private void DeleteTemperatureIcon(TemperatureIcon icon)
        {
            lock (_nidLock)
            {
                if (icon.Created) Shell_NotifyIcon(NIM_DELETE, ref icon.Nid);
                icon.Created = false;
            }
            if (icon.HIcon != IntPtr.Zero) DestroyIcon(icon.HIcon);
            icon.HIcon = IntPtr.Zero;
        }

        /// <summary>Explorer restarted: the shell forgot every icon.</summary>
        private void ReAddTemperatureIcons()
        {
            foreach (var icon in new[] { _gpuIcon, _cpuIcon })
                if (icon != null) AddTemperatureIcon(icon);
        }

        private void RemoveTemperatureIcons()
        {
            if (_cpuIcon != null) DeleteTemperatureIcon(_cpuIcon);
            if (_gpuIcon != null) DeleteTemperatureIcon(_gpuIcon);
            _cpuIcon = _gpuIcon = null;
            if (Interlocked.Exchange(ref _trayIconDemand, 0) == 1)
                TelemetryCoordinator.SetDemand(TelemetryDemand.TrayIcons, false);
        }
    }
}
