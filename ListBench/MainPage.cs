using ListBench.Benchmarks;
using ListBench.Pages;

namespace ListBench;

/// <summary>
/// Home: the list benchmarks (10k rows, then an endless feed), the checks of the full run with their last result,
/// and, once every check has a result, the comparison of MAUI CollectionView against DrawnUI with charts.
/// </summary>
public class MainPage : ContentPage
{
    private bool _autoRunTaken;
    private readonly Canvas? _canvas;

    private static readonly bool Dark = Application.Current?.RequestedTheme == AppTheme.Dark;
    private static readonly Color Back = Dark ? Color.FromArgb("#141218") : Colors.White;
    private static readonly Color Card = Dark ? Color.FromArgb("#2B2930") : Color.FromArgb("#F3EDF7");
    private static readonly Color Ink = Dark ? Colors.White : Color.FromArgb("#212121");
    private static readonly Color Muted = Dark ? Color.FromArgb("#B0A9BA") : Color.FromArgb("#625B71");
    private static readonly Color Line = Dark ? Color.FromArgb("#3B3842") : Color.FromArgb("#E2DAEA");
    // CollectionView in the .NET MAUI purple, DrawnUI in blue to mint
    private static readonly Color NativeColor = Color.FromArgb("#8A63F0");
    private static readonly Color NativeColor2 = Color.FromArgb("#E879C9");
    private static readonly Color DrawnColor = Color.FromArgb("#2E7BF6");
    private static readonly Color DrawnColor2 = Color.FromArgb("#5EE7C4");
    private static readonly Color Done = Color.FromArgb("#43A047");

    /// <summary>A number the comparison shows: its name in the result, its label, which way is better, how it is shown.</summary>
    private sealed record Metric(string Key, string Label, bool LowerIsBetter, Func<double, string> Format);

    private static string Ms(double v) => $"{v:0} ms";
    private static string Mb(double v) => $"{v:0} MB";
    private static string Count(double v) => $"{v:0}";

    // most telling first: what the eye sees while scrolling, then the cost
    private static readonly Metric[] ScrollMetrics =
    {
        new("frames", "Frames drawn in 5 s", false, Count),
        new("long", "Late frames", true, Count),
        new("p99", "Worst 1% frame", true, Ms),
        new("reload", "Reload to first rows", true, Ms),
        new("ws", "Memory", true, Mb),
    };

    private static readonly Metric[] LoadMoreMetrics =
    {
        new("atEnd", "Waiting at the end", true, v => $"{v / 1000:0.0} s"),
        new("rows", "Rows reached in 12 s", false, Count),
        new("long", "Late frames", true, Count),
        new("p99", "Worst 1% frame", true, Ms),
        new("ws", "Memory", true, Mb),
    };

    public MainPage()
    {
        Title = "List Benchmarks";
        BackgroundColor = Back;
        // a launch for one check (BENCH_AUTORUN) shows no home screen: no canvas, so the list measured
        // above it shares the process with nothing of DrawnUI's (GPU memory, caches)
        if (BenchAutoRun.Mode != null)
            return;
        Content = _canvas = new Canvas
        {
            RenderingMode = RenderingModeType.Accelerated,
            Gestures = GesturesMode.Enabled,
            BackgroundColor = Back,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (_canvas != null)
            _canvas.Content = Build(); // results may have changed while a list was open

        if (BenchRunner.Running || _autoRunTaken || BenchAutoRun.Mode is not ("native" or "drawn" or "loadmore-native" or "loadmore-drawn"))
            return;
        _autoRunTaken = true;
        Dispatcher.Dispatch(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(3)); // let the home screen settle, as a person would
            if (BenchAutoRun.Mode is "loadmore-native" or "loadmore-drawn")
                await Navigation.PushAsync(new LoadMorePage(BenchAutoRun.Mode == "loadmore-drawn", BenchAutoRun.Uneven));
            else
                await Navigation.PushAsync(new ListPage(BenchAutoRun.Mode == "drawn", BenchAutoRun.Uneven));
        });
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        // nothing of the home screen stays drawn under a list that is being measured
        // TODO: drop the drawn content here, so nothing of the home screen stays in memory under a list; setting a
        // raster canvas's Content to null crashed in SkiaSharp (SurfaceFactory.DrawSurface) on Android
    }

    private static Page Create(BenchCheck check) => check.Case == "loadmore"
        ? new LoadMorePage(check.Drawn, check.Rows == "uneven")
        : new ListPage(check.Drawn, check.Rows == "uneven");

    private async void StartAll()
    {
        if (BenchRunner.Running)
            return;
        BenchResults.Clear();
        await BenchRunner.RunAllAsync(Navigation, Create, _ => { });
    }

    private SkiaControl Build()
    {
        var results = BenchResults.All.ToDictionary(c => c, BenchResults.Load);
        var ran = results.Count(r => r.Value != null);
        var complete = ran == BenchResults.All.Count;

        return new SkiaScroll
        {
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
            Content = new SkiaStack
            {
                Spacing = 12,
                Padding = new Thickness(16, 16, 16, 32),
                Children = new List<SkiaControl>
                {
                    new SkiaLabel("MAUI CollectionView against DrawnUI: same data, same rows, same view model")
                    {
                        FontSize = 14, TextColor = Muted, UseCache = SkiaCacheType.Image,
                    },

                    StartCard(complete),

                    Header("Lists", "Open one to try it by hand"),
                    Section("10,000 rows", "scroll"),
                    Section("Endless feed: 50 rows per page, 0.8 s network wait, next page asked 20 rows ahead", "loadmore"),

                    Header("Checks", complete
                        ? "All checks have a result"
                        : $"{ran} of {BenchResults.All.Count} have a result"),
                    new SkiaStack
                    {
                        Spacing = 0,
                        Children = BenchResults.All.Select(c => CheckRow(c, results[c])).ToList(),
                    },

                    complete ? Comparison(results) : new SkiaLayer { HeightRequest = 1 },

                    new SkiaLabel("Data, rows and the four timed phases come from the list benchmark of the HorusStudio Material Design Controls sample by Seba Cabrera.")
                    {
                        FontSize = 12, TextColor = Muted, Margin = new Thickness(0, 12, 0, 0), UseCache = SkiaCacheType.Image,
                    },
                }
            }
        };
    }

    /// <summary>The way in: start every check automatically, or open a list below by hand.</summary>
    private SkiaControl StartCard(bool complete) => new SkiaShape
    {
        UseCache = SkiaCacheType.Image, // every card and row is a bitmap: a scroll only moves bitmaps
        CornerRadius = 20,
        Padding = new Thickness(18, 16),
        HorizontalOptions = LayoutOptions.Fill,
        FillGradient = new SkiaGradient
        {
            Type = GradientType.Linear,
            StartXRatio = 0, StartYRatio = 0, EndXRatio = 1, EndYRatio = 1,
            Colors = new List<Color> { DrawnColor, Color.FromArgb("#2BB3A0") },
        },
        Children = new List<SkiaControl>
        {
            new SkiaStack
            {
                Spacing = 12,
                Children = new List<SkiaControl>
                {
                    new SkiaLabel(complete ? "Run all checks again" : "Run all checks")
                    {
                        FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Colors.White,
                    },
                    new SkiaLabel($"Press Start: the app opens each of the {BenchResults.All.Count} lists, scrolls and flings them by itself and shows the results here, about 8 minutes. The screen ignores touches meanwhile. Or open a list below to try it by hand.")
                    {
                        FontSize = 13, TextColor = Colors.White, Opacity = 0.9,
                    },
                    new SkiaShape
                    {
                        CornerRadius = 22,
                        BackgroundColor = Colors.White,
                        Padding = new Thickness(28, 10),
                        AnimationTapped = SkiaTouchAnimation.Ripple,
                        Children = new List<SkiaControl>
                        {
                            new SkiaLabel("Start") { FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = DrawnColor },
                        }
                    }
                    .WithAccessibilityButton("Start", "Runs every check automatically")
                    .OnTapped(me => MainThread.BeginInvokeOnMainThread(StartAll)),
                }
            },
        }
    };

    private static SkiaControl Header(string title, string detail) => new SkiaStack
    {
        UseCache = SkiaCacheType.Image,
        Spacing = 2,
        Margin = new Thickness(0, 12, 0, 0),
        Children = new List<SkiaControl>
        {
            new SkiaLabel(title) { FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Ink },
            new SkiaLabel(detail) { FontSize = 13, TextColor = Muted },
        }
    };

    private static string Name(BenchCheck c) =>
        (c.Drawn ? "DrawnUI" : "CollectionView") + (c.Rows == "uneven" ? ", uneven rows" : ", even rows");

    private static string Detail(BenchCheck c) => c.Case == "loadmore"
        ? c.Drawn ? "SkiaStack, LoadMoreCommand" : "RemainingItemsThreshold"
        : c.Drawn ? c.Rows == "uneven" ? "SkiaStack, MeasureVisible" : "SkiaStack, MeasureFirst" : "XAML row template";

    private SkiaControl Section(string title, string @case) => new SkiaStack
    {
        Spacing = 8,
        Children = new List<SkiaControl>
        {
            new SkiaLabel(title) { FontSize = 14, TextColor = Ink, Opacity = 0.85, UseCache = SkiaCacheType.Image },
            new SkiaGrid
            {
                ColumnSpacing = 8,
                RowSpacing = 8,
                // CollectionView left, DrawnUI right; even rows, then uneven
                Children = BenchResults.All.Where(c => c.Case == @case).Select((c, i) => (SkiaControl)new SkiaShape
                {
                    UseCache = SkiaCacheType.Image,
                    CornerRadius = 16,
                    BackgroundColor = Card,
                    Padding = new Thickness(14, 12),
                    HorizontalOptions = LayoutOptions.Fill,
                    VerticalOptions = LayoutOptions.Fill,
                    AnimationTapped = SkiaTouchAnimation.Ripple,
                    Children = new List<SkiaControl>
                    {
                        new SkiaStack
                        {
                            Spacing = 2,
                            Children = new List<SkiaControl>
                            {
                                new SkiaLabel(Name(c)) { FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = c.Drawn ? DrawnColor : NativeColor },
                                new SkiaLabel(Detail(c)) { FontSize = 12, TextColor = Muted },
                            }
                        },
                    }
                }
                .WithAccessibility(DrawnUi.Models.Aria.RoleButton, Name(c), canInteract: true)
                .OnTapped(me => MainThread.BeginInvokeOnMainThread(() => Navigation.PushAsync(Create(c)))) // taps arrive on the drawing thread
                .SetGrid(i % 2, i / 2)).ToList(),
            }
            .WithColumnDefinitions("*,*"),
        }
    };

    private static SkiaControl CheckRow(BenchCheck c, Dictionary<string, double>? r) => new SkiaGrid
    {
        UseCache = SkiaCacheType.Image,
        ColumnSpacing = 10,
        Padding = new Thickness(0, 8),
        Children = new List<SkiaControl>
        {
            new SkiaShape { Type = ShapeType.Circle, WidthRequest = 10, HeightRequest = 10, BackgroundColor = r != null ? Done : Line }
                .CenterY().SetGrid(0, 0),
            new SkiaStack
            {
                Spacing = 1,
                Children = new List<SkiaControl>
                {
                    new SkiaLabel((c.Case == "loadmore" ? "Feed: " : "10k: ") + Name(c)) { FontSize = 14, TextColor = Ink },
                    new SkiaLabel(r == null ? "not run yet" : Summary(c, r)) { FontSize = 12, TextColor = Muted },
                }
            }.SetGrid(1, 0),
            new SkiaLabel(BenchResults.When(c) ?? "") { FontSize = 11, TextColor = Muted }.CenterY().SetGrid(2, 0),
        }
    }
    .WithColumnDefinitions("Auto,*,Auto");

    private static string Summary(BenchCheck c, Dictionary<string, double> r) =>
        string.Join(" · ", (c.Case == "loadmore" ? LoadMoreMetrics : ScrollMetrics)
            .Where(m => r.ContainsKey(m.Key)).Select(m => $"{m.Label.ToLowerInvariant()} {m.Format(r[m.Key])}"));

    private static SkiaControl Comparison(Dictionary<BenchCheck, Dictionary<string, double>?> results) => new SkiaStack
    {
        Spacing = 12,
        Children = new List<SkiaControl> { Header("Results", "Last result of each check. Bars: purple CollectionView, blue DrawnUI. Memory shows only for checks run one launch each, from the PC: dev/run-all.sh") }
            .Concat(from @case in new[] { "scroll", "loadmore" }
                    from rows in new[] { "even", "uneven" }
                    select Group(@case, rows,
                        results[BenchResults.All.First(c => c.Case == @case && c.Rows == rows && !c.Drawn)]!,
                        results[BenchResults.All.First(c => c.Case == @case && c.Rows == rows && c.Drawn)]!))
            .ToList(),
    };

    private static SkiaControl Group(string @case, string rows, Dictionary<string, double> native, Dictionary<string, double> drawn)
    {
        var metrics = (@case == "loadmore" ? LoadMoreMetrics : ScrollMetrics).Where(m => native.ContainsKey(m.Key) && drawn.ContainsKey(m.Key)).ToList();
        return new SkiaShape
        {
            UseCache = SkiaCacheType.Image, // re-recorded while its bars grow in, then a still bitmap
            CornerRadius = 16,
            BackgroundColor = Card,
            Padding = new Thickness(16, 14),
            HorizontalOptions = LayoutOptions.Fill,
            Children = new List<SkiaControl>
            {
                new SkiaStack
                {
                    Spacing = 12,
                    Children = new List<SkiaControl>
                    {
                        new SkiaLabel((@case == "loadmore" ? "Endless feed" : "10,000 rows") + (rows == "uneven" ? ", uneven rows" : ", even rows"))
                        {
                            FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = Ink,
                        },
                    }
                    .Concat(metrics.Select((m, i) => MetricBars(m, native[m.Key], drawn[m.Key], i)))
                    .ToList(),
                }
            }
        };
    }

    /// <summary>One number for both lists: label, the winner, and a bar each, growing in when shown.</summary>
    private static SkiaControl MetricBars(Metric m, double native, double drawn, int index)
    {
        var max = Math.Max(Math.Max(native, drawn), 0.0001);
        var drawnWins = m.LowerIsBetter ? drawn < native : drawn > native;
        var even = Math.Abs(native - drawn) <= max * 0.03;
        return new SkiaStack
        {
            Spacing = 4,
            Children = new List<SkiaControl>
            {
                new SkiaLayer
                {
                    Children = new List<SkiaControl>
                    {
                        new SkiaLabel(m.Label + (m.LowerIsBetter ? ", lower is better" : ", higher is better")) { FontSize = 13, TextColor = Ink },
                        new SkiaLabel(even ? "even" : drawnWins ? "DrawnUI" : "CollectionView")
                        {
                            FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = even ? Muted : drawnWins ? DrawnColor2 : NativeColor2, // the light end of each gradient
                        }.EndX(),
                    }
                }.FillX(),
                Bar(native / max, m.Format(native), false, index),
                Bar(drawn / max, m.Format(drawn), true, index),
            }
        };
    }

    private static SkiaControl Bar(double ratio, string value, bool drawn, int index) => new SkiaGrid
    {
        ColumnSpacing = 8,
        Children = new List<SkiaControl>
        {
            new SkiaLayer
            {
                HeightRequest = 14,
                Children = new List<SkiaControl>
                {
                    new SkiaShape
                    {
                        CornerRadius = 7,
                        HeightRequest = 14,
                        HorizontalOptions = LayoutOptions.Fill,
                        AnchorX = 0,
                        ScaleX = 0.01, // grows to its share of the longest bar: a transform, no layout pass
                        FillGradient = new SkiaGradient
                        {
                            Type = GradientType.Linear,
                            StartXRatio = 0, StartYRatio = 0, EndXRatio = 1, EndYRatio = 0,
                            Colors = drawn ? new List<Color> { DrawnColor, DrawnColor2 } : new List<Color> { NativeColor, NativeColor2 },
                        },
                    }
                    .Animate(0.8, (me, animator, v, dt) => me.ScaleX = Math.Max(0.01, ratio * v),
                        easing: Easing.CubicOut, delaySeconds: 0.05 * index),
                }
            }.SetGrid(0, 0),
            new SkiaLabel(value) { FontSize = 12, TextColor = Muted, WidthRequest = 64, HorizontalTextAlignment = DrawTextAlignment.End }.CenterY().SetGrid(1, 0),
        }
    }
    .WithColumnDefinitions("*,Auto");
}
