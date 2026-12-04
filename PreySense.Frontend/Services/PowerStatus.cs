using System.Runtime.InteropServices;

namespace PreySense.Frontend.Services
{
    /// <summary>Battery charge from Windows' cached power status (no hardware call).</summary>
    internal static class PowerStatus
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
            public int BatteryLifeTime, BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

        /// <summary>0-100, or null when there is no battery or Windows does not know.</summary>
        public static int? BatteryPercent() =>
            GetSystemPowerStatus(out var status) && status.BatteryLifePercent <= 100 && status.BatteryFlag != 128
                ? status.BatteryLifePercent
                : null;
    }
}
