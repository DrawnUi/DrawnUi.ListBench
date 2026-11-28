namespace ListBench.Benchmarks;

/// <summary>
/// Hands-free runs, set at launch: environment variables (iOS: devicectl --environment-variables) or Android intent
/// extras (adb shell am start ... -e BENCH_AUTORUN drawn).
///   BENCH_AUTORUN = native | drawn         opens that list, runs the protocol (1 cold + 14 warm runs, then one scroll)
///                   loadmore-native | loadmore-drawn   opens the endless feed, watches 12 s of flings the host sends (adb input swipe)
///   BENCH_ROWS    = even (default) | uneven rows with a bio of 1 to 4 lines
///   BENCH_CACHE   = DrawnUI row cache (default ImageDoubleBuffered)
/// </summary>
public static class BenchAutoRun
{
    // set at launch, or by the in-app runner before it opens each list
    public static string? Mode { get; set; } = Read("BENCH_AUTORUN");
    public static bool Uneven { get; set; } = Read("BENCH_ROWS") == "uneven";
    public static string? Cache { get; set; } = Read("BENCH_CACHE");

    /// <summary>BENCH_DRIVE=code: the load more checks scroll from code at one speed (what iOS always does), also on Android.</summary>
    public static readonly bool DriveFromCode = Read("BENCH_DRIVE") == "code";
    public static readonly string? Reserve = Read("BENCH_RESERVE"); // TEMP


    /// <summary>Warm runs after the cold one, the protocol of the original benchmark (15 total).</summary>
    public const int ListWarmRuns = 14;

    /// <summary>Pause before each simulated press, roughly what a person takes.</summary>
    public static readonly TimeSpan HumanPause = TimeSpan.FromSeconds(1.2);

    private static string? Read(string name) => Environment.GetEnvironmentVariable(name)
#if ANDROID
        ?? Platform.CurrentActivity?.Intent?.GetStringExtra(name)
#endif
        ;
}
