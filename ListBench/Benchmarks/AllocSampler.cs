using System.Diagnostics.Tracing;

namespace ListBench.Benchmarks;

/// <summary>Samples .NET allocations by type (runtime AllocationTick events, one per ~100 KB) while it is on.</summary>
public sealed class AllocSampler : EventListener
{
    public static readonly AllocSampler Instance = new();
    public static volatile bool On;
    private readonly Dictionary<string, long> _bytes = new();

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "Microsoft-Windows-DotNETRuntime")
            EnableEvents(source, EventLevel.Verbose, (EventKeywords)0x1);
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        if (!On || e.EventName == null || !e.EventName.StartsWith("GCAllocationTick", StringComparison.Ordinal) || e.PayloadNames == null)
            return;
        var ti = e.PayloadNames.IndexOf("TypeName");
        var ai = e.PayloadNames.IndexOf("AllocationAmount64");
        if (ti < 0 || ai < 0) return;
        var type = e.Payload![ti] as string ?? "?";
        var size = Convert.ToInt64(e.Payload[ai]);
        lock (_bytes) _bytes[type] = _bytes.GetValueOrDefault(type) + size;
    }

    public static void Reset() { lock (Instance._bytes) Instance._bytes.Clear(); }

    public static string Top(int n) { lock (Instance._bytes) return string.Join(" | ", Instance._bytes.OrderByDescending(k => k.Value).Take(n).Select(k => $"{k.Value / 1048576.0:0.0}MB {k.Key}")); }
}
