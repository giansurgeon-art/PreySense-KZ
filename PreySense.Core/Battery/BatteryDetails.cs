using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PreySense.Battery;

/// <summary>
/// Everything Windows' battery driver reports for the system battery. Capacities are in mWh unless
/// <see cref="IsRelative"/> (then they are unitless). Fields the battery does not report are null.
/// </summary>
public sealed record BatteryDetails(
    int? DesignCapacityMwh,
    int? FullChargeCapacityMwh,
    int? RemainingCapacityMwh,
    int? VoltageMv,
    int? RateMw,
    bool Charging,
    bool Discharging,
    bool PowerOnline,
    bool IsRelative,
    int? CycleCount,
    string? Chemistry,
    string? Manufacturer,
    string? DeviceName,
    DateOnly? ManufactureDate,
    double? TemperatureCelsius,
    TimeSpan? EstimatedTimeRemaining)
{
    /// <summary>Full-charge capacity as a share of design capacity, 0-100 (above 100 shown as 100).</summary>
    public double? HealthPercent =>
        DesignCapacityMwh is > 0 and var design && FullChargeCapacityMwh is > 0 and var full
            ? Math.Min(100, full * 100.0 / design) : null;

    /// <summary>Capacity lost to wear, 0-100.</summary>
    public double? WearPercent => HealthPercent is double health ? 100 - health : null;

    public double? ChargePercent =>
        FullChargeCapacityMwh is > 0 and var full && RemainingCapacityMwh is >= 0 and var remaining
            ? Math.Min(100, remaining * 100.0 / full) : null;

    /// <summary>Charge (+) or discharge (−) power in watts; null when unknown.</summary>
    public double? PowerWatts => RateMw is int rate && !IsRelative ? rate / 1000.0 : null;
}

/// <summary>Reads <see cref="BatteryDetails"/> through IOCTL_BATTERY_QUERY_INFORMATION/STATUS. No admin, no firmware call.</summary>
public static unsafe class BatteryDetailsReader
{
    private const uint GenericRead = 0x80000000;
    private const uint FileShareReadWrite = 0x00000003;
    private const uint OpenExisting = 3;
    private const uint IoctlBatteryQueryTag = 0x00294040;
    private const uint IoctlBatteryQueryInformation = 0x00294044;
    private const uint IoctlBatteryQueryStatus = 0x0029404C;
    private const uint UnknownValue = 0xFFFFFFFF;
    private const uint CapacityRelative = 0x40000000;
    private const uint StateOnline = 0x1, StateDischarging = 0x2, StateCharging = 0x4;

    private enum Level { Information = 0, Temperature = 2, EstimatedTime = 3, DeviceName = 4, ManufactureDate = 5, ManufactureName = 6 }

    [StructLayout(LayoutKind.Sequential)]
    private struct QueryInformation { public uint Tag; public Level InformationLevel; public int AtRate; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Information
    {
        public uint Capabilities;
        public byte Technology, Reserved0, Reserved1, Reserved2;
        public uint Chemistry, DesignedCapacity, FullChargedCapacity, DefaultAlert1, DefaultAlert2, CriticalBias, CycleCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaitStatus { public uint Tag, Timeout, PowerState, LowCapacity, HighCapacity; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Status { public uint PowerState, Capacity, Voltage; public int Rate; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ManufactureDateStruct { public byte Day, Month; public ushort Year; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, void* input, uint inputSize,
        void* output, uint outputSize, out uint returned, IntPtr overlapped);

    /// <summary>The first battery that answers, or null when the machine has none.</summary>
    public static BatteryDetails? Read()
    {
        try
        {
            foreach (string path in new Win32BatteryDeviceTransport().EnumerateBatteryDevicePaths())
            {
                using var handle = CreateFile(path, GenericRead, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
                if (handle.IsInvalid) continue;
                if (ReadFrom(handle) is { } details) return details;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Battery details could not be read: {ex.Message}");
        }
        return null;
    }

    private static BatteryDetails? ReadFrom(SafeFileHandle handle)
    {
        uint wait = 0, tag = 0;
        if (!DeviceIoControl(handle, IoctlBatteryQueryTag, &wait, sizeof(uint), &tag, sizeof(uint), out _, IntPtr.Zero) || tag == 0)
            return null;

        Information info = default;
        if (!Query(handle, tag, Level.Information, &info, (uint)sizeof(Information)))
            return null;

        var waitStatus = new WaitStatus { Tag = tag };
        Status status = default;
        bool hasStatus = DeviceIoControl(handle, IoctlBatteryQueryStatus, &waitStatus, (uint)sizeof(WaitStatus),
            &status, (uint)sizeof(Status), out uint statusBytes, IntPtr.Zero) && statusBytes >= (uint)sizeof(Status);

        uint temperature = UnknownValue, seconds = UnknownValue;
        bool hasTemperature = Query(handle, tag, Level.Temperature, &temperature, sizeof(uint));
        bool hasTime = Query(handle, tag, Level.EstimatedTime, &seconds, sizeof(uint));
        ManufactureDateStruct date = default;
        bool hasDate = Query(handle, tag, Level.ManufactureDate, &date, (uint)sizeof(ManufactureDateStruct));

        static int? Known(uint value) => value is 0 or UnknownValue or > int.MaxValue ? null : (int)value;
        bool relative = (info.Capabilities & CapacityRelative) != 0;
        string? chemistry = ChemistryText(info.Chemistry);

        return new BatteryDetails(
            DesignCapacityMwh: Known(info.DesignedCapacity),
            FullChargeCapacityMwh: Known(info.FullChargedCapacity),
            RemainingCapacityMwh: hasStatus && status.Capacity != UnknownValue ? (int)status.Capacity : null,
            VoltageMv: hasStatus ? Known(status.Voltage) : null,
            RateMw: hasStatus && status.Rate != unchecked((int)0x80000000) ? status.Rate : null,
            Charging: hasStatus && (status.PowerState & StateCharging) != 0,
            Discharging: hasStatus && (status.PowerState & StateDischarging) != 0,
            PowerOnline: hasStatus && (status.PowerState & StateOnline) != 0,
            IsRelative: relative,
            CycleCount: info.CycleCount is > 0 and < 100000 ? (int)info.CycleCount : null,
            Chemistry: chemistry,
            Manufacturer: QueryText(handle, tag, Level.ManufactureName),
            DeviceName: QueryText(handle, tag, Level.DeviceName),
            ManufactureDate: hasDate && date.Year is > 1990 and < 2100 && date.Month is >= 1 and <= 12 && date.Day is >= 1 and <= 31
                ? new DateOnly(date.Year, date.Month, Math.Min(date.Day, DateTime.DaysInMonth(date.Year, date.Month))) : null,
            // Tenths of a kelvin; a reading outside -20..90 °C is treated as unsupported.
            TemperatureCelsius: hasTemperature && temperature is > 2532 and < 3632 ? temperature / 10.0 - 273.15 : null,
            EstimatedTimeRemaining: hasTime && seconds is > 0 and < 7 * 24 * 3600 ? TimeSpan.FromSeconds(seconds) : null);
    }

    private static bool Query(SafeFileHandle handle, uint tag, Level level, void* output, uint size)
    {
        var query = new QueryInformation { Tag = tag, InformationLevel = level };
        return DeviceIoControl(handle, IoctlBatteryQueryInformation, &query, (uint)sizeof(QueryInformation),
            output, size, out uint returned, IntPtr.Zero) && returned > 0;
    }

    private static string? QueryText(SafeFileHandle handle, uint tag, Level level)
    {
        char* buffer = stackalloc char[128];
        var query = new QueryInformation { Tag = tag, InformationLevel = level };
        if (!DeviceIoControl(handle, IoctlBatteryQueryInformation, &query, (uint)sizeof(QueryInformation),
                buffer, 128 * sizeof(char), out uint returned, IntPtr.Zero) || returned < 2)
            return null;
        string text = new string(buffer, 0, (int)Math.Min(127, returned / 2)).TrimEnd('\0').Trim();
        return text.Length > 0 ? text : null;
    }

    /// <summary>The four-character chemistry code ("LION", "LiP"), or null.</summary>
    internal static string? ChemistryText(uint chemistry)
    {
        Span<char> chars = stackalloc char[4];
        int length = 0;
        for (int i = 0; i < 4; i++)
        {
            char c = (char)((chemistry >> (8 * i)) & 0xFF);
            if (c == '\0') break;
            if (c < ' ' || c > '~') return null;
            chars[length++] = c;
        }
        string text = new string(chars[..length]).Trim();
        return text.Length > 0 ? text : null;
    }
}
