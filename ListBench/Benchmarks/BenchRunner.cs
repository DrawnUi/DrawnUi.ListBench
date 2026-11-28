namespace ListBench.Benchmarks;

/// <summary>
/// The full run from the home screen's Start button: opens every list of <see cref="BenchResults.All"/> in turn, lets
/// its page run the same protocol as a BENCH_AUTORUN launch, closes it and goes on. Real touches are ignored while it
/// runs (Android: MainActivity.DispatchTouchEvent); the load more checks get flings the runner sends itself through
/// the same touch path a finger takes.
/// </summary>
public static class BenchRunner
{
    public static volatile bool Running;

    /// <summary>True while the runner hands its own touch to the app.</summary>
    public static volatile bool Injecting;

    private static TaskCompletionSource? _check;

    /// <summary>Called by a page when its run has finished and its result is saved.</summary>
    public static void CheckDone() => _check?.TrySetResult();

    public static async Task RunAllAsync(INavigation navigation, Func<BenchCheck, Page> open, Action<string> progress)
    {
        Running = true;
        BenchAutoRun.Cache ??= "Image";
        try
        {
            var n = 0;
            foreach (var check in BenchResults.All)
            {
                progress($"{++n} of {BenchResults.All.Count}");
                BenchAutoRun.Mode = check.AutoRun;
                BenchAutoRun.Uneven = check.Rows == "uneven";
                _check = new TaskCompletionSource();
                await navigation.PushAsync(open(check));
                await Task.WhenAny(_check.Task, Task.Delay(TimeSpan.FromMinutes(5)));
                await navigation.PopAsync();
                // the next list starts without the garbage of the previous one
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
        finally
        {
            _check = null;
            BenchAutoRun.Mode = null;
            Running = false;
        }
    }

    /// <summary>The flings of a load more check: 16 fast swipes up, 0.45 s apart, like the host's adb input swipe.</summary>
    public static async Task FlingAsync()
    {
        for (var i = 0; i < 16; i++)
        {
            await MainThread.InvokeOnMainThreadAsync(SwipeUpAsync);
            await Task.Delay(450);
        }
    }

    private static async Task SwipeUpAsync()
    {
#if ANDROID
        var activity = Platform.CurrentActivity;
        if (activity == null)
            return;
        var info = DeviceDisplay.MainDisplayInfo;
        float x = (float)(info.Width / 2), fromY = (float)(info.Height * 0.79), toY = (float)(info.Height * 0.21);
        const int durationMs = 100, steps = 10;
        long down = Android.OS.SystemClock.UptimeMillis();

        void Send(Android.Views.MotionEventActions action, long at, float y)
        {
            var e = Android.Views.MotionEvent.Obtain(down, at, action, x, y, 0)!;
            e.SetSource(Android.Views.InputSourceType.Touchscreen);
            Injecting = true;
            try { activity.DispatchTouchEvent(e); }
            finally { Injecting = false; e.Recycle(); }
        }

        Send(Android.Views.MotionEventActions.Down, down, fromY);
        for (var s = 1; s <= steps; s++)
        {
            await Task.Delay(durationMs / steps);
            Send(Android.Views.MotionEventActions.Move, Android.OS.SystemClock.UptimeMillis(), fromY + (toY - fromY) * s / steps);
        }
        Send(Android.Views.MotionEventActions.Up, Android.OS.SystemClock.UptimeMillis(), toY);
#else
        await Task.CompletedTask;
#endif
    }
}
