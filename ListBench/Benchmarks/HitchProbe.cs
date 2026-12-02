using System.Diagnostics.Tracing;

namespace ListBench.Benchmarks;

/// <summary>
/// BENCH_HITCH diagnostics (not scored): GC and JIT counters at a scroll's start, every 100 ms for its first second
/// (from a timer thread, so a blocked UI thread still reports) and at its end, one "DIAG" logcat line each, stamped on
/// the clock of SurfaceFlinger's present times.
/// </summary>
public sealed class HitchProbe : IDisposable
{
    readonly int _scroll;
    readonly long _t0 = ListProbe.NowNs();
    readonly System.Threading.Timer _timer;
    int _samples;

    readonly JitListener? _jit;

    public HitchProbe(int scroll)
    {
        _scroll = scroll;
        if (scroll == 0)
            Log(FormattableString.Invariant($"env DOTNET_GCgen0size={Environment.GetEnvironmentVariable("DOTNET_GCgen0size") ?? "-"} server={System.Runtime.GCSettings.IsServerGC} latency={System.Runtime.GCSettings.LatencyMode}"));
        if (scroll == 0)
        {
            _jit = JitListener.Current;
            _jit?.SetStart(_t0);
        }
        Write("start");
        _timer = new System.Threading.Timer(_ =>
        {
            if (Interlocked.Increment(ref _samples) <= 10)
                Write("tick");
        }, null, 100, 100);
        // every collection while the probe lives: gen0 ones come over a second apart, 10 ms polls miss none
        _gcTimer = new System.Threading.Timer(_ => WriteGc(), null, 10, 10);
    }

    readonly System.Threading.Timer _gcTimer;
    static int _lastGcCount = -1;

    static long _lastGcIndex = -1;

    static void Log(string line)
    {
#if ANDROID
        Android.Util.Log.Info("DIAG", line);
#else
        Console.WriteLine("DIAG " + line);
#endif
    }

    /// <summary>The last ephemeral GC, once per GC: what it promoted and how long it paused.</summary>
    void WriteGc()
    {
        var count = GC.CollectionCount(0);
        if (Interlocked.Exchange(ref _lastGcCount, count) == count)
            return;
        var info = GC.GetGCMemoryInfo(GCKind.Ephemeral);
        if (info.Index == Interlocked.Exchange(ref _lastGcIndex, info.Index))
            return;
        var gens = info.GenerationInfo;
        Log(FormattableString.Invariant(
            $"scroll={_scroll} gc index={info.Index} gen={info.Generation} promotedKB={info.PromotedBytes / 1024} pauseMs={info.PauseDurations[0].TotalMilliseconds:0.00} gen0BeforeKB={gens[0].SizeBeforeBytes / 1024} gen1AfterKB={gens[1].SizeAfterBytes / 1024} heapKB={info.HeapSizeBytes / 1024}"));
    }

    void Write(string what)
    {
        WriteGc();
        var now = ListProbe.NowNs();
        Log(FormattableString.Invariant(
            $"scroll={_scroll} {what} t={now} dtMs={(now - _t0) / 1e6:0.0} gc0={GC.CollectionCount(0)} gc1={GC.CollectionCount(1)} gc2={GC.CollectionCount(2)} gcPauseMs={GC.GetTotalPauseDuration().TotalMilliseconds:0.0} allocMB={GC.GetTotalAllocatedBytes() / 1048576.0:0.00} jitMethods={System.Runtime.JitInfo.GetCompiledMethodCount()} jitMs={System.Runtime.JitInfo.GetCompilationTime().TotalMilliseconds:0.0}"));
    }

    public void Dispose()
    {
        _timer.Dispose();
        _gcTimer.Dispose();
        _jit?.Dispose();
        Write("end");
    }
}

/// <summary>
/// BENCH_JITLIST: the runtime's MethodJittingStarted events (JIT keyword 0x10, verbose), one "JITLIST" line each with
/// its time from the scroll's start, the compiling thread (OS id and name) and the method. The listener itself adds
/// work to the process (events are dispatched on a runtime thread).
/// </summary>
sealed class JitListener : System.Diagnostics.Tracing.EventListener
{
    /// <summary>Started a few seconds before the first scroll (BENCH_JITLIST), so its own start-up is over by then.</summary>
    public static JitListener? Current { get; private set; }

    public static void Start()
    {
        if (BenchAutoRun.JitList && Current == null)
            Current = new JitListener();
    }

    long _t0;
    readonly long _offsetTicks = DateTime.UtcNow.Ticks * 100 - ListProbe.NowNs(); // event time (UTC) to NowNs
    readonly Dictionary<ulong, string> _names = new();
    bool _on;

    JitListener()
    {
        _t0 = ListProbe.NowNs();
#if ANDROID
        Log($"ui tid={Android.OS.Process.MyTid()}");
#endif
        _on = true;
        foreach (var source in EventSource.GetSources())
            Enable(source);
    }

    public void SetStart(long t0)
    {
        _t0 = t0;
        Log($"scroll start t={t0}");
    }

    protected override void OnEventSourceCreated(System.Diagnostics.Tracing.EventSource source)
    {
        base.OnEventSourceCreated(source);
        Enable(source);
    }

    void Enable(System.Diagnostics.Tracing.EventSource source)
    {
        if (_on && source.Name == "Microsoft-Windows-DotNETRuntime")
            EnableEvents(source, System.Diagnostics.Tracing.EventLevel.Verbose, (System.Diagnostics.Tracing.EventKeywords)0x10);
    }

    protected override void OnEventWritten(System.Diagnostics.Tracing.EventWrittenEventArgs e)
    {
        if (e.EventName != "MethodJittingStarted_V1" && e.EventName != "MethodJittingStarted" || e.Payload == null)
            return;
        string Get(string name) => e.PayloadNames?.IndexOf(name) is int i and >= 0 ? e.Payload[i]?.ToString() ?? "" : "";
        var at = e.TimeStamp.ToUniversalTime().Ticks * 100 - _offsetTicks;
        var tid = (ulong)e.OSThreadId;
        Log(FormattableString.Invariant($"t={at} relMs={(at - _t0) / 1e6:0.0} tid={tid} thread={Name(tid)} il={Get("MethodILSize")} {Get("MethodNamespace")}::{Get("MethodName")} {Get("MethodSignature")}"));
    }

    string Name(ulong tid)
    {
        lock (_names)
        {
            if (!_names.TryGetValue(tid, out var name))
            {
                try { name = File.ReadAllText($"/proc/self/task/{tid}/comm").Trim().Replace(' ', '_'); } catch { name = "?"; }
                _names[tid] = name;
            }
            return name;
        }
    }

    static void Log(string line)
    {
#if ANDROID
        Android.Util.Log.Info("JITLIST", line);
#else
        Console.WriteLine("JITLIST " + line);
#endif
    }

    public override void Dispose()
    {
        _on = false;
        base.Dispose();
    }
}
