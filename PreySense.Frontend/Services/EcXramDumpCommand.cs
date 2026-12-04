using System;
using System.IO;
using System.Linq;
using System.Threading;
using PreySense.Core.Hardware;
using PreySense.Helpers;

namespace PreySense.Frontend.Services;

/// <summary>
/// Hardware research: <c>PreySense.exe --ec-xram-dump &lt;output folder&gt;</c> (elevated, desktop app closed).
/// Reads the EC's internal XRAM through ITE EC2I (read-only) to look for the factory fan stage table that other
/// Predator models keep at XRAM 0x0800. Dumps 0x0000-0x0FFF twice, the memory-mapped window for comparison, then
/// the 0x0700-0x09FF region under each operating mode. Sets fans to Auto first and restores the original mode.
/// Never writes XRAM or the EC window.
/// </summary>
internal static class EcXramDumpCommand
{
    internal const string Flag = "--ec-xram-dump";
    private const ulong WindowBase = 0xFE800000UL;

    internal static bool IsInvocation(string[] args) =>
        args.Length > 0 && args[0].Equals(Flag, StringComparison.OrdinalIgnoreCase);

    internal static int Run(string[] args, string mutexName)
    {
        string outDir = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "PreySense-XramDump");
        Directory.CreateDirectory(outDir);
        using var log = new StreamWriter(Path.Combine(outDir, "xram.log"), append: false) { AutoFlush = true };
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
        byte? originalMode = wmi.TryGetPowerProfileWmi(out byte mode) ? mode : null;
        try
        {
            var reader = IteEc2iReader.Detect(backend);
            if (reader is null)
            {
                Log("No ITE Super I/O found at 0x2E or 0x4E. Nothing read.");
                File.WriteAllBytes(Path.Combine(outDir, "window.bin"), ReadWindow(backend, 0, 0x1000));
                return 5;
            }
            Log($"ITE chip 0x{reader.ChipId:X4} at 0x{reader.IndexPort:X2}. Operating mode 0x{originalMode:X2}.");
            Log($"Fans to Auto: {wmi.SetFanControlWmi(0)}");
            Thread.Sleep(2000);

            var a = new byte[0x1000];
            var b = new byte[0x1000];
            bool okA = reader.TryRead(0, a);
            bool okB = reader.TryRead(0, b);
            var window = ReadWindow(backend, 0, 0x1000);
            File.WriteAllBytes(Path.Combine(outDir, "xram-a.bin"), a);
            File.WriteAllBytes(Path.Combine(outDir, "xram-b.bin"), b);
            File.WriteAllBytes(Path.Combine(outDir, "window.bin"), window);
            int differ = Enumerable.Range(0, 0x1000).Count(i => a[i] != b[i]);
            int sameAsWindow = Enumerable.Range(0x500, 0x100).Count(i => a[i] == window[i]);
            Log($"XRAM reads ok: {okA}/{okB}. Bytes differing between the two reads: {differ}. " +
                $"ERAM 0x500-0x5FF equal to the window: {sameAsWindow}/256.");

            (string Name, byte Code)[] modes = [("quiet", 0x00), ("eco", 0x06), ("balanced", 0x01), ("performance", 0x04), ("turbo", 0x05)];
            foreach (var (name, code) in modes)
            {
                Log($"Mode {name} 0x{code:X2}: {wmi.SetPowerMode(code)}");
                wmi.InvalidateFanTargets();
                Thread.Sleep(4000);
                var region = new byte[0x300];
                bool ok = reader.TryRead(0x0700, region);
                File.WriteAllBytes(Path.Combine(outDir, $"xram-0700-{name}.bin"), region);
                int fanm = backend.ReadPhysicalByte(WindowBase + 0x554, out byte f) ? f : -1;
                Log($"  read {ok}, FANM {fanm}, 0x0800: {BitConverter.ToString(region, 0x100, 24)}");
            }
            return 0;
        }
        catch (Exception ex)
        {
            Log($"ERROR: {ex}");
            return 4;
        }
        finally
        {
            if (originalMode is byte restore)
            {
                Log($"Restore operating mode 0x{restore:X2}: {wmi.SetPowerMode(restore)}");
                wmi.InvalidateFanTargets();
            }
            backend.Dispose();
            Log("Finished.");
        }
    }

    private static byte[] ReadWindow(IPhysicalMemoryByteAccess memory, int start, int size)
    {
        var buffer = new byte[size];
        for (int i = 0; i < size; i++)
            buffer[i] = memory.ReadPhysicalByte(WindowBase + (ulong)(start + i), out byte value) ? value : (byte)0xEE;
        return buffer;
    }
}
