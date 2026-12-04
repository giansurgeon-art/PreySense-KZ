using System.Runtime.InteropServices;
using PreySense.Core.Configuration;
using PreySense.Mode;

namespace PreySense.Core.Hardware
{
    /// <summary>
    /// Sets the Windows 11 power mode. Uses the documented per-source API (Windows 11 24H2 and later), writing the same
    /// mode for plugged-in and battery use so a power-source change never lands on a stale mode before PreySense applies
    /// the next one. Older builds fall back to the overlay call, which sets the active source only. No admin needed.
    /// </summary>
    public static class WindowsPowerModeService
    {
        private static readonly Guid Efficiency = new("961cc777-2547-4f9d-8174-7d86181b8a7a");
        private static readonly Guid Balanced = Guid.Empty;
        private static readonly Guid Performance = new("ded574b5-45a0-4f42-8737-46345c09c238");

        [DllImport("powrprof.dll")] private static extern uint PowerGetUserConfiguredACPowerMode(out Guid mode);
        [DllImport("powrprof.dll")] private static extern uint PowerGetUserConfiguredDCPowerMode(out Guid mode);
        [DllImport("powrprof.dll")] private static extern uint PowerSetUserConfiguredACPowerMode(ref Guid mode);
        [DllImport("powrprof.dll")] private static extern uint PowerSetUserConfiguredDCPowerMode(ref Guid mode);
        [DllImport("powrprof.dll")] private static extern uint PowerSetActiveOverlayScheme(Guid mode);

        public static Guid? GuidFor(WindowsPowerMode mode) => mode switch
        {
            WindowsPowerMode.Efficiency => Efficiency,
            WindowsPowerMode.Balanced => Balanced,
            WindowsPowerMode.Performance => Performance,
            _ => null
        };

        public static WindowsPowerMode? FromGuid(Guid guid) =>
            guid == Efficiency ? WindowsPowerMode.Efficiency
            : guid == Balanced ? WindowsPowerMode.Balanced
            : guid == Performance ? WindowsPowerMode.Performance
            : null;

        /// <summary>Applies the Windows power mode saved for an Acer mode, or its default.</summary>
        public static bool ApplyForMode(byte acerMode)
        {
            var mode = WindowsPowerPolicy.Resolve(ConfigurationService.Instance.GetCurrent().Tuning, acerMode);
            bool applied = Apply(mode);
            AppLogger.Log($"Windows power mode for 0x{acerMode:X2}: {mode} ({(applied ? "applied" : "failed")})");
            return applied;
        }

        public static bool Apply(WindowsPowerMode mode)
        {
            if (GuidFor(mode) is not Guid target) return true;
            try
            {
                bool ok = true;
                if (PowerGetUserConfiguredACPowerMode(out Guid ac) != 0 || ac != target)
                    ok &= PowerSetUserConfiguredACPowerMode(ref target) == 0;
                if (PowerGetUserConfiguredDCPowerMode(out Guid dc) != 0 || dc != target)
                    ok &= PowerSetUserConfiguredDCPowerMode(ref target) == 0;
                return ok;
            }
            catch (EntryPointNotFoundException)
            {
                try { return PowerSetActiveOverlayScheme(target) == 0; }
                catch (Exception ex) { AppLogger.Log($"Windows power mode overlay failed: {ex.Message}"); return false; }
            }
            catch (Exception ex)
            {
                AppLogger.Log($"Windows power mode failed: {ex.Message}");
                return false;
            }
        }
    }
}
