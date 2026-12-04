using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using PreySense.Core.Hardware;
using PreySense.Helpers;

namespace PreySense.Frontend.Services;

/// <summary>
/// Hardware research: <c>PreySense.exe --ec-fantable-test &lt;output folder&gt;</c> (elevated, desktop app closed).
/// A minimal, reversible write to the PHN16-73 factory fan stage table (EC XRAM 0x0800, ITE EC2I): in Balanced with
/// both fans in Auto, the CPU target RPM of stages 1 and 2 is set to 0 (GPU untouched as a control), the fans are
/// sampled, and the exact four original bytes are restored and the whole 132-byte table verified. Refuses to write
/// unless the live table matches the Balanced snapshot read on 2026-12-04 byte for byte. Restores at 85 °C.
/// </summary>
internal static class EcFanTableWriteTest
{
    internal const string Flag = "--ec-fantable-test";
    private const ulong Eram = 0xFE800500UL;
    private const int StartLimitCelsius = 70, AbortCelsius = 85;
    private const string BalancedTableHex =
        "00FF36003500000000000101053B263A2606D606D601020540353F34073A073A010305443A443907D007D0010405483F483E08660898" +
        "0105054B434C43092E092E0106054E474F4709F60A280007057F4A524B0B220B540008057F7F7F4E0BB80BB80009FF7F7F7F7F0BB80B" +
        "B8000AFF7F7F7F7F0BB80BB8000BFF7F7F7F7F1900180600";
    // Plan "cpu": stage 1 CPU RPM (0x0811-0x0812) and stage 2 CPU RPM (0x081C-0x081D), low byte first.
    private static readonly ushort[] CpuTargets = [0x0812, 0x0811, 0x081D, 0x081C];
    // Plan "idle": CPU and GPU RPM of stages 1-3, to find the idle temperature with both fans stopped.
    private static readonly ushort[] IdleTargets =
        [0x0812, 0x0811, 0x0814, 0x0813, 0x081D, 0x081C, 0x081F, 0x081E, 0x0828, 0x0827, 0x082A, 0x0829];

    internal static bool IsInvocation(string[] args) =>
        args.Length > 0 && args[0].Equals(Flag, StringComparison.OrdinalIgnoreCase);

    internal static int Run(string[] args, string mutexName)
    {
        string outDir = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "PreySense-FanTableTest");
        // "idle" stops both fans on stages 1-3; "idle:<rpm>" sets them to that speed instead.
        string plan = args.Length > 2 ? args[2] : "cpu";
        bool idlePlan = plan.StartsWith("idle", StringComparison.OrdinalIgnoreCase);
        int idleRpm = idlePlan && plan.Length > 5 && int.TryParse(plan[5..], out int rpm) ? Math.Clamp(rpm, 0, 3000) : 0;
        ushort[] Targets = idlePlan ? IdleTargets : CpuTargets;
        int abortCpu = idlePlan ? 75 : AbortCelsius, abortGpu = idlePlan ? 70 : AbortCelsius;
        int modifiedSeconds = idlePlan ? 240 : 30;
        Directory.CreateDirectory(outDir);
        using var log = new StreamWriter(Path.Combine(outDir, "fantable.log"), append: false) { AutoFlush = true };
        void Log(string text) => log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}");

        if (Mutex.TryOpenExisting(mutexName, out var running))
        {
            running.Dispose();
            Log("ABORT: the PreySense desktop app is running. Quit it first.");
            return 2;
        }

        var backend = new PreySenseDriverBackend();
        if (!backend.Initialize(out string? driverError, attemptStartService: true))
        {
            Log($"ABORT: driver unavailable: {driverError}");
            backend.Dispose();
            return 3;
        }

        using var wmi = new WmiController();
        byte[] expected = Convert.FromHexString(BalancedTableHex);
        IteEc2iReader? ec = null;
        bool written = false, restored = false, aborted = false;
        using var csv = new StreamWriter(Path.Combine(outDir, "fantable.csv")) { AutoFlush = true };
        csv.WriteLine("ms,phase,cpuTemp,gpuTemp,cpuRpm,gpuRpm,fanm,af0");
        var clock = Stopwatch.StartNew();

        int Ec(ulong offset) => backend.ReadPhysicalByte(Eram + offset, out byte v) ? v : -1;
        bool Sample(string phase, int seconds)
        {
            long end = clock.ElapsedMilliseconds + seconds * 1000L;
            while (clock.ElapsedMilliseconds < end)
            {
                long started = clock.ElapsedMilliseconds;
                int cpu = Ec(0x58), gpu = Ec(0x59);
                csv.WriteLine(string.Join(",", started, phase, cpu, gpu, Ec(0x5C) << 8 | Ec(0x5D), Ec(0x6A) << 8 | Ec(0x6B),
                    Ec(0x54), Ec(0x5F0)));
                if (cpu >= abortCpu || gpu >= abortGpu)
                {
                    Log($"ABORT: temperature {cpu}/{gpu} °C during {phase}.");
                    return false;
                }
                Thread.Sleep(Math.Max(0, 500 - (int)(clock.ElapsedMilliseconds - started)));
            }
            return true;
        }
        byte[]? ReadTable()
        {
            var a = new byte[expected.Length];
            var b = new byte[expected.Length];
            return ec!.TryRead(IteEc2iReader.FanTableStart, a) && ec.TryRead(IteEc2iReader.FanTableStart, b) &&
                   a.SequenceEqual(b) ? a : null;
        }
        bool Restore()
        {
            bool ok = true;
            foreach (ushort address in Targets.Reverse())
                ok &= ec!.TryWriteFanTableByte(address, expected[address - IteEc2iReader.FanTableStart]);
            var table = ReadTable();
            bool exact = table is not null && table.SequenceEqual(expected);
            Log($"Restore: byte writes {ok}, table exact {exact}");
            return ok && exact;
        }

        try
        {
            ec = IteEc2iReader.Detect(backend);
            if (ec is null || ec.ChipId != 0x5570) { Log($"ABORT: ITE chip 0x5570 not found ({ec?.ChipId:X4})."); return 5; }

            Log($"Balanced: {wmi.SetPowerMode(0x01)}; fans Auto: {wmi.SetFanControlWmi(0)}");
            wmi.InvalidateFanTargets();
            if (!Sample("settle", 15)) { aborted = true; return 4; }

            if (Ec(0x54) != 2 || Ec(0x5F0) != 0x05) { Log($"ABORT: FANM {Ec(0x54)} / fan mode 0x{Ec(0x5F0):X2}, need Balanced + Auto."); return 6; }
            if (Ec(0x58) >= StartLimitCelsius) { Log($"ABORT: CPU {Ec(0x58)} °C, need below {StartLimitCelsius}."); return 6; }
            var baseline = ReadTable();
            if (baseline is null || !baseline.SequenceEqual(expected))
            {
                Log($"ABORT: live table differs from the Balanced snapshot: {(baseline is null ? "unreadable" : Convert.ToHexString(baseline))}");
                return 7;
            }
            File.WriteAllText(Path.Combine(outDir, "recovery.txt"),
                $"Balanced table baseline (XRAM 0x0800, 132 bytes):\n{BalancedTableHex}\nTargets: {string.Join(",", Targets.Select(t => $"0x{t:X4}"))} -> 00\n");

            if (!Sample("baseline", 15)) { aborted = true; return 4; }

            written = true;
            // Targets list each RPM word low byte first: an even index is the low byte.
            byte NewValue(int index) => idlePlan ? (index % 2 == 0 ? (byte)idleRpm : (byte)(idleRpm >> 8)) : (byte)0;
            for (int t = 0; t < Targets.Length; t++)
            {
                ushort address = Targets[t];
                bool ok = ec.TryWriteFanTableByte(address, NewValue(t));
                Log($"Write 0x{address:X4} = {NewValue(t):X2}: {ok}");
                if (!ok) { aborted = true; return 8; }
            }
            var mutated = ReadTable();
            var want = (byte[])expected.Clone();
            for (int t = 0; t < Targets.Length; t++) want[Targets[t] - IteEc2iReader.FanTableStart] = NewValue(t);
            Log($"Mutated table as intended: {mutated is not null && mutated.SequenceEqual(want)}");

            bool held = Sample("modified", modifiedSeconds);
            var after = ReadTable();
            Log($"Table still modified after sampling: {after is not null && after.SequenceEqual(want)}");
            restored = Restore();
            if (!held) { Sample("restored", 20); return restored ? 10 : 9; }
            Sample("restored", 15);
            return restored ? 0 : 9;
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex}");
            aborted = true;
            return 4;
        }
        finally
        {
            if (written && !restored && ec is not null)
            {
                restored = Restore();
                if (!restored)
                    Log($"Restore failed; a mode change reloads the factory table: {wmi.SetPowerMode(0x04)} / {wmi.SetPowerMode(0x01)}");
            }
            backend.Dispose();
            Log(aborted ? "Finished early." : "Finished.");
        }
    }
}
