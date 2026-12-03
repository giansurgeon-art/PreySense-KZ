param(
    [ValidateRange(1, 3600)] [int]$Seconds = 30,
    [string]$Out = "$PSScriptRoot\stalls.csv",
    [ValidateRange(0.1, 1000.0)] [double]$ThresholdMs = 1.0
)
# Detects whole-machine stalls (e.g. SMIs freeze every core): spin threads on several cores read the
# high-resolution clock in a tight loop and record gaps above the threshold. A gap seen by all threads at the same
# moment is a machine-wide freeze, not ordinary preemption.
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
public static class StallProbe
{
    public static List<string> Run(int seconds, int threads, double thresholdMs, out long startQpc)
    {
        var results = new List<string>();
        var list = new List<Thread>();
        long freq = Stopwatch.Frequency;
        long start = Stopwatch.GetTimestamp();
        startQpc = start;
        long end = start + seconds * freq;
        for (int t = 0; t < threads; t++)
        {
            int id = t;
            var th = new Thread(() =>
            {
                var local = new List<string>();
                long last = Stopwatch.GetTimestamp();
                while (true)
                {
                    long now = Stopwatch.GetTimestamp();
                    if (now >= end) break;
                    double gapMs = (now - last) * 1000.0 / freq;
                    if (gapMs >= thresholdMs)
                        local.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "{0},{1:F3},{2:F3},{3},{4}", id, (last - start) * 1000.0 / freq, gapMs, last, now));
                    last = now;
                }
                lock (results) results.AddRange(local);
            }) { Priority = ThreadPriority.Highest, IsBackground = true };
            list.Add(th);
            th.Start();
        }
        foreach (var th in list) th.Join();
        return results;
    }
}
'@
$threads = [int][Math]::Max(2, [Environment]::ProcessorCount / 4)
$startQpc = 0L
$rows = [StallProbe]::Run($Seconds, $threads, $ThresholdMs, [ref]$startQpc)
"thread,atMs,gapMs,startQpc,endQpc" | Set-Content -LiteralPath $Out
$rows | Add-Content -LiteralPath $Out
$clockFrequency = [System.Diagnostics.Stopwatch]::Frequency
[ordered]@{
    startQpc = $startQpc
    endQpc = $startQpc + $Seconds * $clockFrequency
    clockFrequency = $clockFrequency
    threads = $threads
    thresholdMs = $ThresholdMs
} | ConvertTo-Json | Set-Content -LiteralPath "$Out.window.json"
"threads=$threads rows=$($rows.Count) thresholdMs=$ThresholdMs"
