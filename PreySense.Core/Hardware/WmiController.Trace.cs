using System.Diagnostics;
using System.Management;
using System.Threading.Channels;

namespace PreySense.Helpers;

public partial class WmiController
{
    private static readonly WmiCallTrace? CallTrace = WmiCallTrace.TryStart();

    private static ManagementBaseObject GetWmiMethodParameters(ManagementObject obj, string method)
    {
        using var trace = CallTrace?.Start("GetMethodParameters", fields: method);
        return obj.GetMethodParameters(method);
    }

    private static ManagementBaseObject InvokeWmi(ManagementObject obj, string method,
        ManagementBaseObject input, ulong? payload = null, string? fields = null)
    {
        using var trace = CallTrace?.Start(method, payload, fields);
        return obj.InvokeMethod(method, input, null);
    }

    private sealed class WmiCallTrace
    {
        private readonly Channel<Call> _calls = Channel.CreateUnbounded<Call>(new UnboundedChannelOptions
        {
            SingleReader = true
        });

        public static WmiCallTrace? TryStart()
        {
            string directory = AppContext.BaseDirectory;
            if (!File.Exists(Path.Combine(directory, "wmi-trace.enabled")))
                return null;

            var trace = new WmiCallTrace();
            string path = Path.Combine(directory, $"wmi-trace-{Environment.ProcessId}-{DateTime.UtcNow:yyyyMMddHHmmssfff}.csv");
            _ = Task.Run(() => trace.WriteAsync(path));
            return trace;
        }

        public Measurement Start(string method, ulong? payload = null, string? fields = null) =>
            new(this, method, payload, fields, DateTime.UtcNow, Stopwatch.GetTimestamp());

        private async Task WriteAsync(string path)
        {
            try
            {
                using var writer = new StreamWriter(path) { AutoFlush = true };
                await writer.WriteLineAsync("startedUtc,startQpc,endQpc,durationMs,method,payload");
                await foreach (var call in _calls.Reader.ReadAllAsync())
                {
                    var elapsed = Stopwatch.GetElapsedTime(call.StartQpc, call.EndQpc);
                    string payload = call.Payload is ulong number ? $"0x{number:X}" : call.Fields ?? "";
                    await writer.WriteLineAsync(FormattableString.Invariant(
                        $"{call.StartedUtc:O},{call.StartQpc},{call.EndQpc},{elapsed.TotalMilliseconds:F6},{call.Method},{payload}"));
                }
            }
            catch (Exception ex)
            {
                _calls.Writer.TryComplete();
                AppLogger.Error($"WMI trace failed ({path}): {ex.Message}");
            }
        }

        public readonly struct Measurement(WmiCallTrace trace, string method, ulong? payload, string? fields,
            DateTime startedUtc, long startQpc) : IDisposable
        {
            public void Dispose()
            {
                long endQpc = Stopwatch.GetTimestamp();
                trace._calls.Writer.TryWrite(new Call(startedUtc, startQpc, endQpc, method, payload, fields));
            }
        }

        private readonly record struct Call(DateTime StartedUtc, long StartQpc, long EndQpc,
            string Method, ulong? Payload, string? Fields);
    }
}
