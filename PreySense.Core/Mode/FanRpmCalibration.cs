using System;

namespace PreySense.Mode;

/// <summary>
/// What a Custom WMI request guarantees in RPM. On Acer firmware the request is a boost over the speed the
/// firmware already wants for the current temperature and operating mode: 0 % keeps that speed, 100 % is the
/// fan's maximum, and in between the fan runs at the firmware's speed plus that share of the remaining headroom.
/// The firmware's own speed is not exposed, so the only firm figure is the minimum: the request's share of the
/// maximum (what the fan gets when the firmware's own speed is zero). See docs/ec-phn16-73.md.
/// </summary>
public sealed class FanRpmCalibration
{
    public string Model { get; }
    /// <summary>Measured top speed (100 % or Max), identical in every operating mode.</summary>
    public int CpuMaxRpm { get; }
    public int GpuMaxRpm { get; }

    private FanRpmCalibration(string model, int cpuMaxRpm, int gpuMaxRpm)
    {
        Model = model;
        CpuMaxRpm = cpuMaxRpm;
        GpuMaxRpm = gpuMaxRpm;
    }

    public int MaxRpm(bool gpu) => gpu ? GpuMaxRpm : CpuMaxRpm;

    /// <summary>Lowest speed a request produces: its share of the maximum.</summary>
    public static int MinimumRpm(int percent, int maxRpm) =>
        (int)Math.Round(Math.Clamp(percent, 0, 100) / 100.0 * Math.Max(0, maxRpm));

    /// <summary>
    /// Predator PHN16-73 (board Macan_ARX, BIOS V1.28): top speeds read from the EC's live RPM at 100 % and Max
    /// in all five operating modes (CPU 6323-6341, GPU 6056-6091).
    /// </summary>
    public static FanRpmCalibration Phn16_73 { get; } = new("Predator PHN16-73", 6323, 6073);

    /// <summary>The calibration for a machine, matched on the exact product or board name; null when unknown.</summary>
    public static FanRpmCalibration? For(string? productName, string? boardName) =>
        string.Equals(productName?.Trim(), "Predator PHN16-73", StringComparison.OrdinalIgnoreCase)
        || string.Equals(boardName?.Trim(), "Macan_ARX", StringComparison.OrdinalIgnoreCase)
            ? Phn16_73
            : null;

    private static readonly Lazy<FanRpmCalibration?> Current = new(() =>
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            return For(key?.GetValue("SystemProductName") as string, key?.GetValue("BaseBoardProduct") as string);
        }
        catch (Exception) { return null; }
    });

    /// <summary>Calibration for this laptop, read once from the firmware identity in the registry.</summary>
    public static FanRpmCalibration? ForThisMachine => Current.Value;
}
