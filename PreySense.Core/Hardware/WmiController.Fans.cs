using PreySense.Core.Hardware;
using PreySense.Core.Services;
using PreySense.Mode;

namespace PreySense.Helpers;

public partial class WmiController
{
    public bool SetFanBehavior(byte mode)
    {
        ulong value = mode switch
        {
            0 => 0x410009ul,
            1 => 0x820009ul,
            2 => 0xC30009ul,
            _ => 0x410009ul
        };
        return SendCommand(AcerWmi.GamingMethods.SetFanBehavior, value).success;
    }

    public void InvalidateFanTargets()
    {
        lock (_lock) { _lastSetFanMode = -1; }
    }

    public bool SetCpuFanSpeed(int percent) => SetFanDuty(1, percent);
    public bool SetGpuFanSpeed(int percent) => SetFanDuty(4, percent);

    private bool SetFanDuty(int fan, int percent)
    {
        int duty = EcFanPolicy.ClampDuty(percent);
        ulong payload = (ulong)(((duty * 25600) / 100) & 0xFF00) + (uint)fan;
        return SendCommand(AcerWmi.GamingMethods.SetFanSpeed, payload).success;
    }

    public bool SetStartupFanSpeeds(byte cpuSpeed, byte gpuSpeed)
    {
        lock (_lock)
        {
            cpuSpeed = EcFanPolicy.ClampDuty(cpuSpeed);
            gpuSpeed = EcFanPolicy.ClampDuty(gpuSpeed);
            try
            {
                if (Phn16_73EcTelemetry.TryApplyStartupFanSpeedsForThisMachine(cpuSpeed, gpuSpeed, () => SetFanBehavior(2)))
                {
                    _lastSetFanMode = 2;
                    _lastSetCpuSpeed = cpuSpeed;
                    _lastSetGpuSpeed = gpuSpeed;
                    return true;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error($"Could not activate staged startup fan speeds: {ex.Message}");
            }

            _lastSetFanMode = -1;
            return SetFanControlWmi(2, cpuSpeed, gpuSpeed);
        }
    }

    /// <summary>On the verified PHN16-73, Custom request changes are written to the EC without an SMI.</summary>
    public static bool CustomFanSpeedChangesSkipFirmware => Phn16_73EcTelemetry.DirectCustomFanSpeedsAvailable;

    private static bool TrySetCustomFanSpeedsDirect(int cpuSpeed, int gpuSpeed)
    {
        try
        {
            return Phn16_73EcTelemetry.TrySetCustomFanSpeedsForThisMachine((byte)cpuSpeed, (byte)gpuSpeed);
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Direct EC fan speed write failed, using WMI: {ex.Message}");
            return false;
        }
    }

    public bool SetFanControlWmi(int mode, int cpuSpeed = 50, int gpuSpeed = 50)
    {
        lock (_lock)
        {
            cpuSpeed = EcFanPolicy.ClampDuty(cpuSpeed);
            gpuSpeed = EcFanPolicy.ClampDuty(gpuSpeed);
            if (_lastSetFanMode < 0 && Phn16_73EcTelemetry.ReadFanSettingsForThisMachine() is { } current &&
                current.CpuMode == mode && current.GpuMode == mode)
            {
                _lastSetFanMode = mode;
                _lastSetCpuSpeed = current.CpuDuty ?? -1;
                _lastSetGpuSpeed = current.GpuDuty ?? -1;
            }
            bool force = mode != _lastSetFanMode;
            if (!force && (mode != 2 || cpuSpeed == _lastSetCpuSpeed && gpuSpeed == _lastSetGpuSpeed))
                return true;
            // Already in Custom: on the verified PHN16-73 the new requests go straight to the EC, without an SMI.
            if (!force && TrySetCustomFanSpeedsDirect(cpuSpeed, gpuSpeed))
            {
                _lastSetCpuSpeed = cpuSpeed;
                _lastSetGpuSpeed = gpuSpeed;
                return true;
            }
            if (force && !SetFanBehavior((byte)mode)) return false;
            if (mode == 2)
            {
                if ((force || cpuSpeed != _lastSetCpuSpeed) && !SetCpuFanSpeed(cpuSpeed)) return false;
                if ((force || gpuSpeed != _lastSetGpuSpeed) && !SetGpuFanSpeed(gpuSpeed)) return false;
            }
            _lastSetFanMode = mode;
            _lastSetCpuSpeed = cpuSpeed;
            _lastSetGpuSpeed = gpuSpeed;
            return true;
        }
    }
}
