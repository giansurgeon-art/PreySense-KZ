using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using PreySense.Core.Hardware;
using PreySense.Helpers;

namespace PreySense.Frontend.Services;

/// <summary>
/// Hardware research: <c>PreySense.exe --ec-efn-test &lt;output folder&gt;</c> (elevated, desktop app closed).
/// Enters Custom once over WMI, then writes the applied fan requests EFN1/EFN2 (ERAM 0x49/0x4A) directly and
/// samples the EC (no WMI while sampling) to see whether the firmware keeps them, whether the fans follow and
/// whether Custom stays active (0x564 bits 4-5). Each direct write is logged with its QPC timestamp so a
/// concurrent StallProbe run can tell whether it caused a machine-wide pause. Always restores fan Auto.
/// </summary>
internal static class EcEfnWriteTest
{
    internal const string Flag = "--ec-efn-test";
    private const ulong Eram = 0xFE800500UL;
    private const int AbortCelsius = 90;
    private const int SampleMs = 500;

    internal static bool IsInvocation(string[] args) =>
        args.Length > 0 && args[0].Equals(Flag, StringComparison.OrdinalIgnoreCase);

    private sealed record Step(string Label, int Seconds, byte? Cpu, byte? Gpu);

    internal static int Run(string[] args, string mutexName)
    {
        string outDir = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "PreySense-EfnTest");
        Directory.CreateDirectory(outDir);
        using var log = new StreamWriter(Path.Combine(outDir, "efn.log"), append: false) { AutoFlush = true };
        void Log(string text) => log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} qpc={Stopwatch.GetTimestamp()} {text}");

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
        Step[] steps =
        [
            new("wmi-custom-30", 12, null, null),
            new("efn-70", 25, 70, 70),
            new("efn-20", 30, 20, 20),
            new("efn-cpu70-gpu30", 25, 70, 30),
            new("efn-hold", 15, null, null),
        ];

        using var csv = new StreamWriter(Path.Combine(outDir, "efn.csv")) { AutoFlush = true };
        csv.WriteLine("ms,qpc,step,efn1,efn2,af0,af1,af2,f564,cpuTemp,gpuTemp,cpuRpm,gpuRpm");
        var clock = Stopwatch.StartNew();
        bool aborted = false;
        try
        {
            wmi.InvalidateFanTargets();
            Log($"Start. WMI Custom 30/30: {wmi.SetFanControlWmi(2, 30, 30)}");
            foreach (var step in steps)
            {
                if (step.Cpu is byte cpu && step.Gpu is byte gpu)
                {
                    int flags = Read(memory, 0x64);
                    if ((flags & 0x30) != 0x30)
                        Log($"WARN: 0x564=0x{flags:X2}, Custom bits not set before {step.Label}.");
                    long before = Stopwatch.GetTimestamp();
                    bool w1 = memory.WritePhysicalByte(Eram + 0x49, cpu);
                    bool w2 = memory.WritePhysicalByte(Eram + 0x4A, gpu);
                    long after = Stopwatch.GetTimestamp();
                    Log($"Step {step.Label}: direct write EFN1={cpu} ({w1}) EFN2={gpu} ({w2}) qpcStart={before} qpcEnd={after}");
                }
                else Log($"Step {step.Label}: no write");

                long end = clock.ElapsedMilliseconds + step.Seconds * 1000L;
                while (clock.ElapsedMilliseconds < end)
                {
                    long started = clock.ElapsedMilliseconds;
                    int cpuTemp = Read(memory, 0x58), gpuTemp = Read(memory, 0x59);
                    csv.WriteLine(string.Join(",", started, Stopwatch.GetTimestamp(), step.Label,
                        Read(memory, 0x49), Read(memory, 0x4A),
                        Read(memory, 0x5F0), Read(memory, 0x5F1), Read(memory, 0x5F2), Read(memory, 0x64),
                        cpuTemp, gpuTemp,
                        Read(memory, 0x5C) << 8 | Read(memory, 0x5D), Read(memory, 0x6A) << 8 | Read(memory, 0x6B)));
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
            // One WMI read at the end to cross-check the EC tachometers.
            Log($"WMI RPM after test: cpu {wmi.CpuFanRpm} gpu {wmi.GpuFanRpm}");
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
            memory.Dispose();
            Log(aborted ? "Finished early." : "Finished.");
        }
        return aborted ? 4 : 0;
    }

    private static int Read(IPhysicalMemoryByteAccess memory, ulong offset) =>
        memory.ReadPhysicalByte(Eram + offset, out byte value) ? value : -1;
}
