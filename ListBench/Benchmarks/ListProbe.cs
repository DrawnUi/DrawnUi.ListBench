using System.Diagnostics;

namespace ListBench.Benchmarks;

/// <summary>
/// Measures what the list benchmark's four phases leave out, the same way for every list control:
/// the time until the first frame shows rows, frame gaps while the list is scrolled at a fixed speed,
/// and memory. One clock for all of it: the platform's own frame callback on the UI thread
/// (CADisplayLink on iOS, Choreographer on Android), so a frame the UI thread delivers late shows up
/// as a long gap whichever control made it late.
/// </summary>
public static class ListProbe
{
    public const double ScrollDistance = 20000; // points, about 250 rich rows
    public const double ScrollSeconds = 5;

    public static double Ms(long from, long to) => (to - from) * 1000.0 / Stopwatch.Frequency;

    /// <summary>
    /// BENCH_DIAG=1: the in-app diagnostics (render clock, per-frame events, allocation sampling, row timing). Scored
    /// runs leave them off: the host times them from outside (dev/measure.sh), from the frames the system presented.
    /// </summary>
    public static bool Diag => BenchAutoRun.Diag;

    /// <summary>Rows drawn / placeholders counted: needed to find the first frame with rows after a reload.</summary>
    public static volatile bool CountRows = true;

    /// <summary>CLOCK_MONOTONIC in ns, the clock of SurfaceFlinger's present times (Stopwatch on Android).</summary>
    public static long NowNs() => (long)(Stopwatch.GetTimestamp() * (1e9 / Stopwatch.Frequency));

    public static long ToNs(long timestamp) => (long)(timestamp * (1e9 / Stopwatch.Frequency));

    /// <summary>A moment the host lines up with the presented frames: "LISTBENCH mark name t=ns ...".</summary>
    public static void Mark(string name, long ns, string extra = "") => Log($"mark {name} t={ns}{extra}");

    /// <summary>Vsync time (ns) of the platform frame callback running now, and of the one before.</summary>
    public static long VsyncNs, PreviousVsyncNs;

    /// <summary>Calls <paramref name="tick"/> on the UI thread at every screen refresh until it returns false.</summary>
    public static void EachFrame(Func<bool> tick)
    {
#if IOS || MACCATALYST
        CoreAnimation.CADisplayLink? link = null;
        link = CoreAnimation.CADisplayLink.Create(() =>
        {
            if (!tick())
            {
                link?.Invalidate();
                link = null;
            }
        });
        if (OperatingSystem.IsIOSVersionAtLeast(15))
            link.PreferredFrameRateRange = new CoreAnimation.CAFrameRateRange { Minimum = 60, Maximum = 120, Preferred = 120 };
        link.AddToRunLoop(Foundation.NSRunLoop.Main, Foundation.NSRunLoopMode.Common);
#elif ANDROID
        global::Android.Views.Choreographer.Instance!.PostFrameCallback(new FrameCallback(tick));
#else
        Application.Current!.Dispatcher.StartTimer(TimeSpan.FromMilliseconds(16), tick);
#endif
    }

    /// <summary>Milliseconds from <paramref name="start"/> to the first frame where <paramref name="shown"/> is true.</summary>
    public static Task<double> MsUntilAsync(long start, Func<bool> shown)
    {
        var tcs = new TaskCompletionSource<double>();
        EachFrame(() =>
        {
            if (!shown())
                return true;
            tcs.TrySetResult(Ms(start, Stopwatch.GetTimestamp()));
            return false;
        });
        return tcs.Task;
    }

    /// <summary>
    /// Scrolls by calling <paramref name="scrollTo"/> with the target offset (points from the top) once per frame,
    /// at a constant speed, and summarizes the gaps between frames.
    /// </summary>
    public static Task<string> ScrollAsync(Action<double>? scrollTo, Func<(int Blank, int Shown)>? sample = null)
    {
        var tcs = new TaskCompletionSource<string>();
        var gaps = new List<double>(1024);
        int framesWithBlank = 0, framesAllBlank = 0;
        var allBlankAt = new List<int>();
        long blankRows = 0, shownRows = 0;
        long start = 0, last = 0;
        EachFrame(() =>
        {
            var now = Stopwatch.GetTimestamp();
            if (start == 0)
            {
                start = last = now;
                Mark("scroll-start", ToNs(now));
                return true;
            }
            gaps.Add(Ms(last, now));
            last = now;
            if (sample != null)
            {
                // rows drawn as placeholders since the previous frame, against rows on screen now
                var (blank, shown) = sample();
                blank = Math.Min(blank, shown);
                if (blank > 0) framesWithBlank++;
                if (shown > 0 && blank >= shown) { framesAllBlank++; if (allBlankAt.Count < 30) allBlankAt.Add(gaps.Count); }
                blankRows += blank;
                shownRows += shown;
            }
            var progress = Math.Min(1, Ms(start, now) / (ScrollSeconds * 1000));
            scrollTo?.Invoke(progress * ScrollDistance);
            if (progress < 1)
                return true;
            Mark("scroll-end", ToNs(now));
            var blankInfo = sample == null ? "" : FormattableString.Invariant($" blankFrames={framesWithBlank} allBlankFrames={framesAllBlank} blankRows={(shownRows > 0 ? blankRows * 100.0 / shownRows : 0):0.0}% allBlankAt={string.Join(",", allBlankAt)}");
            tcs.TrySetResult(Summary(gaps) + blankInfo);
            return false;
        });
        return tcs.Task;
    }

    private static string Summary(List<double> gaps)
    {
        gaps.Sort();
        var median = At(gaps, 0.5);
        // a frame is long when it took 1.5x the usual one: the display rate itself (60 or 120) comes out of the median
        var longFrames = gaps.Count(g => g > median * 1.5);
        return FormattableString.Invariant(
            $"frames={gaps.Count} median={median:0.0} p95={At(gaps, 0.95):0.0} p99={At(gaps, 0.99):0.0} max={gaps[^1]:0.0} long={longFrames}");
    }

    private static double At(List<double> sorted, double q) => sorted[Math.Min(sorted.Count - 1, (int)(q * sorted.Count))];

    public static string Memory() => FormattableString.Invariant(
        $"gc={GC.GetTotalMemory(false) / 1048576.0:0.0}MB ws={ProcessMemoryBytes() / 1048576.0:0.0}MB");

    /// <summary>
    /// Memory of the whole process. iOS reports no working set to .NET (Environment.WorkingSet is 0 there): it takes
    /// the footprint the system and Xcode count (task_info TASK_VM_INFO, phys_footprint).
    /// </summary>
    public static long ProcessMemoryBytes()
    {
#if IOS || MACCATALYST
        unsafe
        {
            var info = stackalloc int[128];
            var count = 128;
            if (task_info(mach_task_self(), 22 /* TASK_VM_INFO */, info, ref count) == 0)
                return *(long*)((byte*)info + 144); // phys_footprint
        }
        return 0;
#else
        return Environment.WorkingSet;
#endif
    }

#if IOS || MACCATALYST
    [System.Runtime.InteropServices.DllImport("/usr/lib/libSystem.dylib")]
    private static extern uint mach_task_self();

    [System.Runtime.InteropServices.DllImport("/usr/lib/libSystem.dylib")]
    private static extern unsafe int task_info(uint task, int flavor, int* info, ref int count);
#endif

    /// <summary>
    /// Frames DrawnUI presented, timed on its render thread: gaps between frame ends and the time each frame took
    /// to draw. Filled only while <see cref="RenderClockOn"/>.
    /// </summary>
    public static volatile bool RenderClockOn;
    private static readonly List<(double Gap, double Busy)> _renderFrames = new(1024);
    private static long _renderLastEnd, _renderStart;

    /// <summary>Render thread id, known from the first frame drawn (counters use it to tell render-thread work).</summary>
    public static volatile int RenderThreadId;

    /// <summary>What happened in each DrawnUI frame: filled by the page, read when a frame ends.</summary>
    public static Func<string>? FrameEvents;
    private static readonly List<(double Gap, double Busy, double At, string Events)> _attributed = new(1024);
    private static int _gc0, _gc1, _gc2;
    private static long _clockStart;

    private static long _renderAlloc, _renderAllocStart, _totalAllocStart;

    public static void RenderFrameStarted()
    {
        if (!Diag) return;
        RenderThreadId = Environment.CurrentManagedThreadId;
        if (RenderClockOn) { _renderStart = Stopwatch.GetTimestamp(); _renderAllocStart = GC.GetAllocatedBytesForCurrentThread(); }
    }

    public static string AllocationSummary() => FormattableString.Invariant(
        $"allocMB total={(GC.GetTotalAllocatedBytes(false) - _totalAllocStart) / 1048576.0:0.0} renderThread={_renderAlloc / 1048576.0:0.0}");

    public static void RenderFrameEnded()
    {
        if (!Diag || !RenderClockOn) return;
        var now = Stopwatch.GetTimestamp();
        lock (_renderFrames)
        {
            if (_renderLastEnd != 0)
            {
                var gap = Ms(_renderLastEnd, now);
                var busy = _renderStart != 0 ? Ms(_renderStart, now) : 0;
                _renderFrames.Add((gap, busy));
                _renderAlloc += GC.GetAllocatedBytesForCurrentThread() - _renderAllocStart;
                int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
                var gc = g2 > _gc2 ? "gc2 " : g1 > _gc1 ? "gc1 " : g0 > _gc0 ? "gc0 " : "";
                _gc0 = g0; _gc1 = g1; _gc2 = g2;
                _attributed.Add((gap, busy, Ms(_clockStart, now), gc + FrameEvents?.Invoke()));
            }
            _renderLastEnd = now;
        }
    }

    public static event Action? ScrollStarting;

    public static void RenderClockReset()
    {
        lock (_renderFrames)
        {
            _renderFrames.Clear(); _attributed.Clear(); _renderLastEnd = 0; _clockStart = Stopwatch.GetTimestamp();
            _renderAlloc = 0; _totalAllocStart = GC.GetTotalAllocatedBytes(false);
            _gc0 = GC.CollectionCount(0); _gc1 = GC.CollectionCount(1); _gc2 = GC.CollectionCount(2);
        }
        ScrollStarting?.Invoke();
    }

    /// <summary>The long frames (over 1.5x the median gap) with what happened in each, and counts per cause.</summary>
    public static string LongFrameReport()
    {
        lock (_renderFrames)
        {
            if (_attributed.Count == 0) return "";
            var median = _attributed.Select(f => f.Gap).OrderBy(g => g).ElementAt(_attributed.Count / 2);
            var longFrames = _attributed.Where(f => f.Gap > median * 1.5).ToList();
            var causes = longFrames.SelectMany(f => f.Events.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Split('=')[0]).Distinct())
                .GroupBy(c => c).Select(g => $"{g.Key}:{g.Count()}");
            var list = string.Join(" | ", longFrames.Take(25).Select(f => FormattableString.Invariant($"t={f.At:0}ms gap={f.Gap:0} busy={f.Busy:0} {f.Events}")));
            return $"long={longFrames.Count} causes[{string.Join(",", causes)}] frames: {list}";
        }
    }

    public static string RenderClockSummary()
    {
        lock (_renderFrames)
        {
            if (_renderFrames.Count == 0) return "";
            var gaps = _renderFrames.Select(f => f.Gap).OrderBy(g => g).ToList();
            var busy = _renderFrames.Select(f => f.Busy).OrderBy(g => g).ToList();
            var median = At(gaps, 0.5);
            return FormattableString.Invariant(
                $" render: frames={gaps.Count} median={median:0.0} p95={At(gaps, 0.95):0.0} p99={At(gaps, 0.99):0.0} long={gaps.Count(g => g > median * 1.5)} busyP50={At(busy, 0.5):0.0} busyP99={At(busy, 0.99):0.0}");
        }
    }

    public static void Log(string line) => Console.WriteLine("LISTBENCH " + line);

    /// <summary>True when the native list shows at least one row.</summary>
    public static bool NativeRowsShown(CollectionView view)
    {
#if IOS || MACCATALYST
        return FindCollectionView(view) is { } list && list.VisibleCells.Length > 0;
#elif ANDROID
        return view.Handler?.PlatformView is AndroidX.RecyclerView.Widget.RecyclerView list && list.ChildCount > 0;
#else
        return true;
#endif
    }

    /// <summary>Moves the native list to an offset in points from the top, no animation.</summary>
    public static Action<double> NativeScroller(CollectionView view)
    {
#if IOS || MACCATALYST
        var list = FindCollectionView(view)!;
        return y => list.SetContentOffset(new CoreGraphics.CGPoint(0, y), false);
#elif ANDROID
        var list = (AndroidX.RecyclerView.Widget.RecyclerView)view.Handler!.PlatformView!;
        var density = DeviceDisplay.MainDisplayInfo.Density;
        var done = 0;
        return y =>
        {
            var px = (int)Math.Round(y * density) - done;
            list.ScrollBy(0, px);
            done += px;
        };
#else
        return _ => { };
#endif
    }

#if IOS || MACCATALYST
    internal static UIKit.UICollectionView? FindCollectionView(CollectionView view)
    {
        static UIKit.UICollectionView? Find(UIKit.UIView v)
        {
            if (v is UIKit.UICollectionView list)
                return list;
            foreach (var sub in v.Subviews)
                if (Find(sub) is { } found)
                    return found;
            return null;
        }
        return view.Handler?.PlatformView is UIKit.UIView native ? Find(native) : null;
    }
#endif

#if ANDROID
    private sealed class FrameCallback : Java.Lang.Object, global::Android.Views.Choreographer.IFrameCallback
    {
        private readonly Func<bool> _tick;
        public FrameCallback(Func<bool> tick) => _tick = tick;

        public void DoFrame(long frameTimeNanos)
        {
            if (frameTimeNanos != VsyncNs) { PreviousVsyncNs = VsyncNs; VsyncNs = frameTimeNanos; }
            if (_tick())
                global::Android.Views.Choreographer.Instance!.PostFrameCallback(this);
        }
    }
#endif
}
