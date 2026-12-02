using System;
using System.Collections.Generic;

namespace PreySense.Mode;

/// <summary>
/// Measured fan speed for a Custom WMI request on a specific laptop: RPM at 0 %, 50 % and 100 % per operating mode
/// and fan, interpolated linearly in between. The firmware maps the request per mode (the same 50 % gives ~3200 RPM
/// in Quiet and ~4200 in Performance), so one formula cannot serve every mode.
/// </summary>
public sealed class FanRpmCalibration
{
    public readonly record struct Points(int AtZero, int AtHalf, int AtFull)
    {
        public int Estimate(int percent)
        {
            percent = Math.Clamp(percent, 0, 100);
            return percent <= 50
                ? (int)Math.Round(AtZero + (AtHalf - AtZero) * percent / 50.0)
                : (int)Math.Round(AtHalf + (AtFull - AtHalf) * (percent - 50) / 50.0);
        }
    }

    private readonly IReadOnlyDictionary<byte, (Points Cpu, Points Gpu)> _modes;

    public string Model { get; }

    private FanRpmCalibration(string model, IReadOnlyDictionary<byte, (Points Cpu, Points Gpu)> modes)
    {
        Model = model;
        _modes = modes;
    }

    /// <summary>Estimated RPM for a request in an operating mode, or null when the mode was not measured.</summary>
    public int? Estimate(byte mode, bool gpu, int percent) =>
        _modes.TryGetValue(mode, out var fans) ? (gpu ? fans.Gpu : fans.Cpu).Estimate(percent) : null;

    /// <summary>
    /// Predator PHN16-73 (board Macan_ARX, BIOS V1.28), measured idle on AC from the EC's live RPM
    /// (docs/ec-phn16-73.md). In Eco, Quiet and Turbo a 0 % request lets the firmware stop the fans when cool.
    /// </summary>
    public static FanRpmCalibration Phn16_73 { get; } = new("Predator PHN16-73", new Dictionary<byte, (Points, Points)>
    {
        [0x06] = (new(0, 3172, 6341), new(0, 3024, 6056)),        // Eco
        [0x00] = (new(0, 3242, 6341), new(0, 3136, 6056)),        // Quiet
        [0x01] = (new(1755, 4022, 6323), new(1810, 3892, 6073)),  // Balanced
        [0x04] = (new(1998, 4216, 6323), new(2000, 4065, 6073)),  // Performance
        [0x05] = (new(0, 4126, 6323), new(0, 4030, 6073)),        // Turbo
    });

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
