using Microsoft.Win32;
using PreySense.Mode;

namespace PreySense.Core.Hardware;

/// <summary>EC telemetry and settings verified on the PHN16-73 (Macan_ARX).</summary>
public sealed class Phn16_73EcTelemetry
{
    private const ulong EramBase = 0xFE800500;
    private const ulong OperatingModeOffset = 0x54; // FANM
    private const ulong OperatingModeMirrorOffset = 0x5F4;
    private const ulong FanModeOffset = 0x5F0;
    private const ulong CpuFanRequestOffset = 0x5F1;
    private const ulong GpuFanRequestOffset = 0x5F2;
    internal const ulong CpuFanRequestAddress = EramBase + CpuFanRequestOffset;
    internal const ulong GpuFanRequestAddress = EramBase + GpuFanRequestOffset;
    private const ulong CpuAppliedFanRequestOffset = 0x49; // EFN1
    private const ulong GpuAppliedFanRequestOffset = 0x4A; // EFN2
    internal const ulong CpuAppliedFanRequestAddress = EramBase + CpuAppliedFanRequestOffset;
    internal const ulong GpuAppliedFanRequestAddress = EramBase + GpuAppliedFanRequestOffset;
    private const int BothFansAuto = 0x05;
    private const int BothFansCustom = 0x0F;
    // 0x564 bits 4-5 are set while the firmware runs the fans from the Custom requests (0x41 Auto, 0x71 Custom).
    private const ulong CustomOwnershipOffset = 0x64;
    private const int CustomOwnershipMask = 0x30;
    private const ulong CpuTemperatureOffset = 0x58;
    private const ulong GpuTemperatureOffset = 0x59;
    private const ulong CpuRpmOffset = 0x5C;
    private const ulong GpuRpmOffset = 0x6A;
    // DSDT ERAM: BHUS (bit 4) is the user setting and BHCS (bit 5) tracks the active mode.
    private const ulong BatteryHealthOffset = 0x74;
    private const byte BatteryHealthMask = 0x30;
    // This byte contains the configured seconds written through either APGe or EC HID.
    private const ulong KeyboardBacklightTimeoutOffset = 0xF2;
    private const ulong UsbChargingStatusOffset = 0x64;
    private const int UsbChargingEnabledMask = 0x80;
    private const ulong UsbChargingCutoffOffset = 0xD2;
    private const ulong OverdrivePanelIdOffset = 0x5E4;
    private const ulong OverdrivePanelTypeOffset = 0x5EA;
    private static readonly Lazy<Phn16_73EcTelemetry?> FirmwareSettingsReader = new(CreateFirmwareSettingsReader);
    private readonly IPhysicalMemoryByteAccess _memory;

    internal Phn16_73EcTelemetry(IPhysicalMemoryByteAccess memory) => _memory = memory;

    public static Phn16_73EcTelemetry? ForThisMachine() =>
        FanRpmCalibration.ThisMachineHasPhn16_73EcLayout && CpuDriverRuntime.Backend is { } memory
            ? new(memory)
            : null;

    public int? ReadCpuTemperature() => ReadTemperature(CpuTemperatureOffset);
    public int? ReadGpuTemperature() => ReadTemperature(GpuTemperatureOffset);

    internal static int? ReadBatteryHealthModeForThisMachine() => FirmwareSettingsReader.Value?.ReadBatteryHealthMode();
    internal static int? ReadKeyboardBacklightTimeoutForThisMachine() => FirmwareSettingsReader.Value?.ReadKeyboardBacklightTimeout();
    internal static byte? ReadOperatingModeForThisMachine() => FirmwareSettingsReader.Value?.ReadOperatingMode();
    internal static int? ReadUsbChargingLevelForThisMachine() => FirmwareSettingsReader.Value?.ReadUsbChargingLevel();
    internal static bool? ReadLcdOverdriveForThisMachine() => FirmwareSettingsReader.Value?.ReadLcdOverdrive();
    internal static (int CpuMode, int GpuMode, int? CpuDuty, int? GpuDuty)? ReadFanSettingsForThisMachine() =>
        FirmwareSettingsReader.Value?.ReadFanSettings();
    internal static bool TryApplyStartupFanSpeedsForThisMachine(byte cpu, byte gpu, Func<bool> activate) =>
        FirmwareSettingsReader.Value?.TryApplyStartupFanSpeeds(cpu, gpu, activate) == true;
    internal static bool DirectCustomFanSpeedsAvailable => FirmwareSettingsReader.Value is not null;
    internal static bool TrySetCustomFanSpeedsForThisMachine(byte cpu, byte gpu) =>
        FirmwareSettingsReader.Value?.TrySetCustomFanSpeeds(cpu, gpu) == true;

    private static Phn16_73EcTelemetry? CreateFirmwareSettingsReader()
    {
        if (!FanRpmCalibration.ThisMachineHasPhn16_73EcLayout) return null;
        try
        {
            using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            return string.Equals(bios?.GetValue("BIOSVersion") as string, "V1.28", StringComparison.OrdinalIgnoreCase)
                ? ForThisMachine() : null;
        }
        catch (Exception) { return null; }
    }

    internal int? ReadBatteryHealthMode()
    {
        if (ReadSettingByte(BatteryHealthOffset) is not int state || state == byte.MaxValue) return null;

        return (state & BatteryHealthMask) switch
        {
            0 => 0,
            BatteryHealthMask => 1,
            _ => null
        };
    }

    internal int? ReadKeyboardBacklightTimeout() =>
        ReadSettingByte(KeyboardBacklightTimeoutOffset) is int seconds && seconds <= 120 ? seconds : null;

    internal byte? ReadOperatingMode()
    {
        byte? mode = ReadSettingByte(OperatingModeOffset) switch
        {
            0 => 5, // Turbo
            1 => 4, // Performance
            2 => 1, // Balanced
            3 => 0, // Quiet
            4 => 6, // Eco
            _ => null
        };
        return mode is byte expected && ReadEcByte(OperatingModeMirrorOffset) == expected ? expected : null;
    }

    internal int? ReadUsbChargingLevel()
    {
        if (ReadSettingByte(UsbChargingStatusOffset) is not int status || status is 0 or byte.MaxValue ||
            ReadEcByte(UsbChargingCutoffOffset) is not int cutoff || cutoff is not (10 or 20 or 30))
            return null;

        return (status & UsbChargingEnabledMask) != 0 ? cutoff : 0;
    }

    private bool? ReadLcdOverdrive() =>
        ReadSettingByte(OverdrivePanelTypeOffset) == LcdOverdriveUefi.VerifiedPanelType &&
        ReadEcByte(OverdrivePanelIdOffset) == LcdOverdriveUefi.VerifiedPanelId ? LcdOverdriveUefi.Read() : null;

    internal (int CpuMode, int GpuMode, int? CpuDuty, int? GpuDuty)? ReadFanSettings()
    {
        if (ReadSettingByte(FanModeOffset) is not int flags || flags > 0x0F) return null;

        // Two bits per fan: 1 = Auto, 2 = Max, 3 = Custom. The firmware can mix modes.
        int cpuMode = (flags & 0x03) - 1;
        int gpuMode = (flags >> 2) - 1;
        if (cpuMode < 0 || gpuMode < 0) return null;

        return (cpuMode, gpuMode,
            cpuMode == 2 ? ReadAppliedFanDuty(CpuFanRequestOffset, CpuAppliedFanRequestOffset) : null,
            gpuMode == 2 ? ReadAppliedFanDuty(GpuFanRequestOffset, GpuAppliedFanRequestOffset) : null);
    }

    internal bool TryApplyStartupFanSpeeds(byte cpu, byte gpu, Func<bool> activate)
    {
        if (cpu > 100 || gpu > 100 || ReadSettingByte(FanModeOffset) != BothFansAuto ||
            ReadEcByte(CpuFanRequestOffset) is not int previousCpu || previousCpu > 100 ||
            ReadEcByte(GpuFanRequestOffset) is not int previousGpu || previousGpu > 100)
            return false;

        // In Auto these bytes only cache future Custom requests. The OEM mode command loads both.
        bool activated = false;
        try
        {
            if ((cpu != previousCpu && !WriteEcByte(CpuFanRequestOffset, cpu)) ||
                (gpu != previousGpu && !WriteEcByte(GpuFanRequestOffset, gpu)) ||
                ReadEcByte(FanModeOffset) != BothFansAuto || ReadEcByte(CpuFanRequestOffset) != cpu ||
                ReadEcByte(GpuFanRequestOffset) != gpu)
                return false;

            activated = activate();
            return activated && ReadFanSettings() is { CpuMode: 2, GpuMode: 2 } current &&
                current.CpuDuty == cpu && current.GpuDuty == gpu;
        }
        finally
        {
            if (!activated && ReadEcByte(FanModeOffset) == BothFansAuto)
            {
                RestoreStagedFanRequest(CpuFanRequestOffset, cpu, previousCpu);
                RestoreStagedFanRequest(GpuFanRequestOffset, gpu, previousGpu);
            }
        }
    }

    /// <summary>
    /// Changes the Custom requests of both fans without the WMI call (and its firmware SMI pause). Only while
    /// both fans already run in Custom. On BIOS V1.28 the firmware keeps a direct write to the applied requests
    /// EFN1/EFN2 and the fans follow it (docs/ec-phn16-73.md). The cached requests are written first so a firmware
    /// reload, such as re-entering Custom, applies the same values. False means the caller must use WMI.
    /// </summary>
    internal bool TrySetCustomFanSpeeds(byte cpu, byte gpu)
    {
        if (cpu > 100 || gpu > 100 || ReadSettingByte(FanModeOffset) != BothFansCustom ||
            ReadEcByte(CustomOwnershipOffset) is not int ownership ||
            (ownership & CustomOwnershipMask) != CustomOwnershipMask)
            return false;

        return WriteEcByte(CpuFanRequestOffset, cpu) && WriteEcByte(GpuFanRequestOffset, gpu) &&
               WriteEcByte(CpuAppliedFanRequestOffset, cpu) && WriteEcByte(GpuAppliedFanRequestOffset, gpu) &&
               ReadEcByte(CpuAppliedFanRequestOffset) == cpu && ReadEcByte(GpuAppliedFanRequestOffset) == gpu;
    }

    private void RestoreStagedFanRequest(ulong offset, byte staged, int original)
    {
        if (staged != original && ReadEcByte(offset) == staged)
            WriteEcByte(offset, (byte)original);
    }

    private bool WriteEcByte(ulong offset, byte value) => _memory.WritePhysicalByte(EramBase + offset, value);

    private int? ReadAppliedFanDuty(ulong requestOffset, ulong appliedOffset) =>
        ReadEcByte(requestOffset) is int requested && requested <= 100 && ReadEcByte(appliedOffset) == requested
            ? requested : null;

    // An all-zero EC window can otherwise look like a valid disabled setting.
    private int? ReadSettingByte(ulong offset) =>
        ReadCpuTemperature() is not null ? ReadEcByte(offset) : null;

    private int? ReadEcByte(ulong offset) =>
        _memory.ReadPhysicalByte(EramBase + offset, out byte value) ? value : null;

    public (int? Cpu, int? Gpu) ReadFanRpms(bool cpu, bool gpu) =>
        (cpu ? ReadRpm(CpuRpmOffset) : null, gpu ? ReadRpm(GpuRpmOffset) : null);

    private int? ReadTemperature(ulong offset) =>
        _memory.ReadPhysicalByte(EramBase + offset, out byte value) && value is > 0 and <= 125 ? value : null;

    private int? ReadRpm(ulong offset)
    {
        // The EC can update the tachometer between byte reads. Retry a rollover once.
        ulong address = EramBase + offset;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (!_memory.ReadPhysicalByte(address, out byte high)
                || !_memory.ReadPhysicalByte(address + 1, out byte low)
                || !_memory.ReadPhysicalByte(address, out byte highAfter))
                return null;

            if (high == highAfter)
            {
                int rpm = (high << 8) | low;
                return rpm <= 10_000 ? rpm : null;
            }
        }
        return null;
    }
}
