using ListBench.ViewModels;

namespace ListBench.Benchmarks;

/// <summary>
/// What both list pages (native CollectionView and DrawnUI) run on top of the four timed phases:
/// "rows" after every run (bind start to the first frame showing rows, then memory) and, at the end of
/// the BENCH_AUTORUN protocol, one scroll at constant speed (frame gaps, then memory).
/// </summary>
public static class ListBenchDriver
{
    /// <summary>Bind to the first frame with rows, of the last run.</summary>
    public static double LastRowsMs;

    public static void TrackRows(BenchmarkListViewModel vm, string kind, Func<bool> rowsShown)
    {
        var run = 0;
        vm.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName != nameof(BenchmarkListViewModel.Items) || vm.Items.Count == 0)
                return;
            var n = ++run;
            var ms = await ListProbe.MsUntilAsync(vm.BindStartTimestamp, rowsShown);
            ListProbe.Log(FormattableString.Invariant($"rows kind={kind} run={n} ms={ms:0.0} {ListProbe.Memory()}"));
            LastRowsMs = ms;
        };
    }

    /// <summary>
    /// BENCH_AUTORUN: press "Run benchmark" the same number of times as the manual protocol. Waits on CanRun
    /// (the button's own IsEnabled) through PropertyChanged, so nothing polls while a run is being timed.
    /// Then scrolls the list once.
    /// </summary>
    public static async void AutoRunAsync(BenchmarkListViewModel vm, string kind, Func<Action<double>> scroller, Func<string>? describe = null, Func<(int Blank, int Shown)>? sample = null, Action? ownScroll = null)
    {
        for (var i = 0; i < BenchAutoRun.ListWarmRuns; i++)
        {
            do
            {
                await WhenCanRunAsync(vm);
                await Task.Delay(BenchAutoRun.HumanPause);
            } while (!vm.CanRun);

            vm.LoadItemsCommand.Execute(null);
        }

        await WhenCanRunAsync(vm);
        await Task.Delay(TimeSpan.FromSeconds(2));
        // the host resets the platform frame statistics on this line (adb shell dumpsys gfxinfo <app> reset)
        ListProbe.Log($"scroll ready kind={kind}");
        await Task.Delay(TimeSpan.FromSeconds(2));
        _ = AllocSampler.Instance;
        AllocSampler.Reset();
        AllocSampler.On = true;
        ListProbe.RenderClockReset();
        ListProbe.RenderClockOn = true;
        // a list that scrolls itself (DrawnUI: its own animator, inside its frames) only gets watched;
        // the native list is moved from the platform frame callback, where it moves itself too
        ownScroll?.Invoke();
        var frames = await ListProbe.ScrollAsync(ownScroll != null ? null : scroller(), sample);
        ListProbe.RenderClockOn = false;
        AllocSampler.On = false;
        var line = $"scroll kind={kind} {frames}{ListProbe.RenderClockSummary()} {ListProbe.Memory()} {describe?.Invoke()}";
        ListProbe.Log(line);
        SaveResult("scroll", kind == "drawnui", line);
        ListProbe.Log("longframes " + ListProbe.LongFrameReport());
        ListProbe.Log("alloctypes " + AllocSampler.Top(14));
        ListProbe.Log("alloc " + ListProbe.AllocationSummary() + " " + describe?.Invoke());
        Console.WriteLine("LISTBENCH autorun done");
        BenchRunner.CheckDone();
    }

    /// <summary>
    /// Keeps the numbers the home screen compares. DrawnUI frames are counted on its render thread (the frames it
    /// presents), native ones on the platform frame clock: each list on the clock of its own frames.
    /// </summary>
    public static void SaveResult(string @case, bool drawn, string line)
    {
        var v = BenchResults.Parse(line);
        double Get(string name) => drawn && v.TryGetValue("render." + name, out var r) ? r : v.GetValueOrDefault(name);
        var result = new Dictionary<string, double>
        {
            ["frames"] = Get("frames"),
            ["long"] = Get("long"),
            ["p99"] = Get("p99"),
        };
        // one process per check (a BENCH_AUTORUN launch): its memory is the list's own; the in-app runner keeps
        // every check in one process, where memory adds up and says nothing about one list
        if (!BenchRunner.Running)
            result["ws"] = v.TryGetValue("ws", out var ws) ? ws : v.GetValueOrDefault("render.ws"); // after the render clock on DrawnUI lines
        if (@case == "scroll")
            result["reload"] = Math.Round(LastRowsMs, 1);
        else
        {
            result["rows"] = v.GetValueOrDefault("rows");
            result["atEnd"] = v.GetValueOrDefault("atEndMs");
        }
        BenchResults.Save(@case, drawn, result);
    }

    private static Task WhenCanRunAsync(BenchmarkListViewModel vm)
    {
        if (vm.CanRun)
            return Task.CompletedTask;

        var tcs = new TaskCompletionSource();
        void OnChanged(object? s, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(BenchmarkListViewModel.CanRun) && vm.CanRun)
            {
                vm.PropertyChanged -= OnChanged;
                tcs.TrySetResult();
            }
        }
        vm.PropertyChanged += OnChanged;
        return tcs.Task;
    }
}
