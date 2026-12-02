using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using PreySense.Core.Hardware;
using PreySense.Helpers;

namespace PreySense.Frontend.Services;

/// <summary>
/// Hardware research: <c>PreySense.exe --ec-research &lt;output folder&gt;</c> (elevated, desktop app closed).
/// Reads the embedded controller's memory window while stepping the fans through Auto, Max and Custom
/// percentages over the same Acer WMI calls the app uses, so the samples can be diffed offline to find
/// fan-related EC registers. Never writes to the EC. Aborts above <see cref="AbortCelsius"/> and always
/// restores fan Auto and the original operating mode.
/// </summary>
internal static class EcResearchCommand
{
    internal const string Flag = "--ec-research";
    // Quanta EC memory window: ACPI ERAM (OperationRegion SystemMemory 0xFE800500, 256 bytes) sits inside it.
    private const ulong WindowBase = 0xFE800000UL;
    private const int WindowSize = 0x1000;
    private const int AbortCelsius = 90;
    private const int SampleMs = 500;

    internal static bool IsInvocation(string[] args) =>
        args.Length > 0 && args[0].Equals(Flag, StringComparison.OrdinalIgnoreCase);

    private sealed record Step(string Label, int Seconds, int FanMode, int CpuPercent, int GpuPercent, byte? PowerMode = null);

    internal static int Run(string[] args, string mutexName)
    {
        string outDir = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "PreySense-EcResearch");
        Directory.CreateDirectory(outDir);
        using var log = new StreamWriter(Path.Combine(outDir, "research.log"), append: false) { AutoFlush = true };
        void Log(string text) => log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}");

        if (Mutex.TryOpenExisting(mutexName, out var running))
        {
            running.Dispose();
            Log("ABORT: the PreySense desktop app is running. Quit it first.");
            return 2;
        }

        var memory = new PreySenseDriverBackend();
        if (!memory.Initialize(out string? driverError, attemptStartService: true))
        {
            Log($"ABORT: driver unavailable: {driverError}");
            memory.Dispose();
            return 3;
        }

        using var wmi = new WmiController();
        byte? originalMode = wmi.TryGetPowerProfileWmi(out byte mode) ? mode : null;
        Log($"Start. Operating mode 0x{originalMode:X2}. Window 0x{WindowBase:X}+0x{WindowSize:X}.");

        // Identity + a static dump first (read-only).
        File.WriteAllBytes(Path.Combine(outDir, "window-initial.bin"), ReadWindow(memory));

        // Plan "modes": the Custom 0/50/100 % response under every operating mode (RPM calibration).
        // Each mode starts from the value that needs the least slowing down, since speeds drop slowly.
        string plan = args.Length > 2 ? args[2].ToLowerInvariant() : "full";
        var steps = plan == "modes" ? ModeCalibrationSteps() : plan == "verify" ? VerifyZeroSteps() : new List<Step>
        {
            new("auto", 20, 0, 0, 0),
            new("max", 25, 1, 0, 0),
            new("auto-after-max", 20, 0, 0, 0),
            new("custom-0", 20, 2, 0, 0),
            new("custom-25", 20, 2, 25, 25),
            new("custom-50", 20, 2, 50, 50),
            new("custom-75", 20, 2, 75, 75),
            new("custom-100", 20, 2, 100, 100),
            new("custom-50-again", 20, 2, 50, 50),
            new("custom-cpu100-gpu0", 20, 2, 100, 0),
            new("custom-cpu0-gpu100", 20, 2, 0, 100),
            // Same 50 % request under the quietest and a fast operating mode: duty vs. headroom.
            new("custom-50-quiet", 25, 2, 50, 50, 0x00),
            new("custom-50-performance", 25, 2, 50, 50, 0x04),
            new("auto-final", 15, 0, 0, 0),
        };
        File.WriteAllText(Path.Combine(outDir, "steps.json"), System.Text.Json.JsonSerializer.Serialize(steps));

        using var samples = new StreamWriter(Path.Combine(outDir, "samples.csv")) { AutoFlush = true };
        using var frames = new FileStream(Path.Combine(outDir, "frames.bin"), FileMode.Create, FileAccess.Write);
        samples.WriteLine("index,ms,step,fanMode,cpuPct,gpuPct,cpuTemp,gpuTemp,cpuRpm,gpuRpm,wmiCpuRpm,wmiGpuRpm");
        var clock = Stopwatch.StartNew();
        int index = 0;
        bool aborted = false;
        try
        {
            foreach (var step in steps)
            {
                if (step.PowerMode is byte power)
                {
                    bool okMode = wmi.SetPowerMode(power);
                    Log($"Operating mode 0x{power:X2}: {okMode}");
                    wmi.InvalidateFanTargets();
                }
                bool ok = wmi.SetFanControlWmi(step.FanMode, step.CpuPercent, step.GpuPercent);
                Log($"Step {step.Label}: fan mode {step.FanMode} cpu {step.CpuPercent}% gpu {step.GpuPercent}% -> {ok}");
                long stepEnd = clock.ElapsedMilliseconds + step.Seconds * 1000L;
                while (clock.ElapsedMilliseconds < stepEnd)
                {
                    long started = clock.ElapsedMilliseconds;
                    int cpuTemp = wmi.CpuTemp, gpuTemp = wmi.GpuTemp;
                    var window = ReadWindow(memory);
                    // CPUF/GPUF are big-endian (high byte first); WMI RPM (rounded to 100) cross-checks them.
                    int cpuRpm = window[0x55C] << 8 | window[0x55D];
                    int gpuRpm = window[0x56A] << 8 | window[0x56B];
                    int wmiCpuRpm = wmi.CpuFanRpm, wmiGpuRpm = wmi.GpuFanRpm;
                    frames.Write(window);
                    samples.WriteLine(string.Join(",", index++, started, step.Label, step.FanMode, step.CpuPercent,
                        step.GpuPercent, cpuTemp, gpuTemp, cpuRpm, gpuRpm, wmiCpuRpm, wmiGpuRpm));
                    if (cpuTemp >= AbortCelsius || gpuTemp >= AbortCelsius)
                    {
                        Log($"ABORT: temperature {cpuTemp}/{gpuTemp} °C.");
                        aborted = true;
                        break;
                    }
                    int wait = SampleMs - (int)(clock.ElapsedMilliseconds - started);
                    if (wait > 0) Thread.Sleep(wait);
                }
                if (aborted) break;
            }
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex}");
            aborted = true;
        }
        finally
        {
            wmi.InvalidateFanTargets();
            Log($"Restore fan Auto: {wmi.SetFanControlWmi(0)}");
            if (originalMode is byte restore)
                Log($"Restore operating mode 0x{restore:X2}: {wmi.SetPowerMode(restore)}");
            File.WriteAllBytes(Path.Combine(outDir, "window-final.bin"), ReadWindow(memory));
            memory.Dispose();
            Log(aborted ? "Finished early." : "Finished.");
        }
        return aborted ? 4 : 0;
    }

    // Plan "verify": does a 0 % request really stop the fans in Turbo while Balanced keeps a floor?
    private static List<Step> VerifyZeroSteps() =>
    [
        new("turbo-0", 40, 2, 0, 0, 0x05),
        new("balanced-0", 40, 2, 0, 0, 0x01),
        new("turbo-0-again", 40, 2, 0, 0, 0x05),
        new("auto-final", 10, 0, 0, 0),
    ];

    private static List<Step> ModeCalibrationSteps()
    {
        var steps = new List<Step>();
        (string Name, byte Code)[] modes = [("eco", 0x06), ("quiet", 0x00), ("balanced", 0x01), ("performance", 0x04), ("turbo", 0x05)];
        bool ascending = true;
        foreach (var (name, code) in modes)
        {
            int[] order = ascending ? [0, 50, 100] : [100, 50, 0];
            for (int k = 0; k < order.Length; k++)
                steps.Add(new Step($"{name}-{order[k]}", order[k] == 0 && !ascending ? 30 : 20, 2, order[k], order[k],
                    k == 0 ? code : null));
            ascending = !ascending;
        }
        steps.Add(new Step("auto-final", 10, 0, 0, 0));
        return steps;
    }

    private static byte[] ReadWindow(IPhysicalMemoryByteAccess memory)
    {
        var buffer = new byte[WindowSize];
        for (int i = 0; i < WindowSize; i++)
            buffer[i] = memory.ReadPhysicalByte(WindowBase + (ulong)i, out byte value) ? value : (byte)0xEE;
        return buffer;
    }
}
