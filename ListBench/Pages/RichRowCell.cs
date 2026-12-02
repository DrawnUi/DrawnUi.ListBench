using ListBench.Benchmarks;
using ListBench.Models;

namespace ListBench.Pages;

/// <summary>Colors of the rich row, read from the same theme values the XAML template binds.</summary>
public sealed record RowPalette(Color Surface, Color Text, Color Pill, Color OnPill)
{
    public static RowPalette Current() => Application.Current?.RequestedTheme == AppTheme.Dark
        ? new(Color.FromArgb("#36343B"), Colors.White, Color.FromArgb("#4A4458"), Color.FromArgb("#E8DEF8"))
        : new(Color.FromArgb("#E6E0E9"), Color.FromArgb("#212121"), Color.FromArgb("#E8DEF8"), Color.FromArgb("#4A4458"));
}

/// <summary>The RichRowTemplate of BenchmarkListPage.xaml, drawn: avatar with initials, name, email, tag pills, score pill, department, status dot.</summary>
public sealed class RichRowCell : SkiaDynamicDrawnCell
{
    private SkiaShape _avatar, _scorePill, _dot;
    private SkiaLabel _initials, _title, _email, _bio, _tag1, _tag2, _score, _department, _status;

    private static readonly List<WeakReference<RichRowCell>> _all = new();

    /// <summary>Cells alive and the bitmaps their caches hold, for the memory probe.</summary>
    public static string CacheMemory()
    {
        int alive = 0, front = 0, previous = 0;
        long bytes = 0;
        lock (_all)
            foreach (var w in _all)
                if (w.TryGetTarget(out var c) && !c.IsDisposed)
                {
                    alive++;
                    if (c.RenderObject is { } f) { front++; bytes += Size(f); }
                    if (c.RenderObjectPrevious is { } p) { previous++; bytes += Size(p); }
                }
        return FormattableString.Invariant($"cells={alive} front={front} previous={previous} cacheMB={bytes / 1048576.0:0}");
    }

    static long Size(CachedObject c) => c.Image != null ? (long)c.Image.Width * c.Image.Height * 4
        : c.Surface != null ? (long)c.Surface.Canvas.DeviceClipBounds.Width * c.Surface.Canvas.DeviceClipBounds.Height * 4 : 0;

    public RichRowCell(RowPalette palette, bool withBio = false)
    {
        if (ListProbe.Diag)
        {
            lock (_all) _all.Add(new WeakReference<RichRowCell>(this));
            if (ListProbe.RenderClockOn) Interlocked.Increment(ref CreatedInScroll);
        }
        HorizontalOptions = LayoutOptions.Fill;
        Padding = new Thickness(16, 4);
        UseCache = Enum.TryParse<SkiaCacheType>(BenchAutoRun.Cache, out var cache) ? cache : SkiaCacheType.ImageDoubleBuffered;

        Children = new List<SkiaControl>
        {
            new SkiaShape
            {
                CornerRadius = 14,
                BackgroundColor = palette.Surface,
                HorizontalOptions = LayoutOptions.Fill,
                Padding = new Thickness(12, 10),
                Children = new List<SkiaControl>
                {
                    new SkiaGrid
                    {
                        ColumnSpacing = 12,
                        Children = new List<SkiaControl>
                        {
                            new SkiaShape
                            {
                                Type = ShapeType.Circle,
                                WidthRequest = 44,
                                HeightRequest = 44,
                                VerticalOptions = LayoutOptions.Center,
                                Children = new List<SkiaControl>
                                {
                                    new SkiaLabel { FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Colors.White }
                                        .Center().Assign(out _initials),
                                }
                            }.Assign(out _avatar).SetGrid(0, 0),

                            new SkiaStack
                            {
                                Spacing = 3,
                                VerticalOptions = LayoutOptions.Center,
                                Children = new List<SkiaControl>
                                {
                                    new SkiaLabel { FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = palette.Text, MaxLines = 1 }
                                        .Assign(out _title),
                                    new SkiaLabel { FontSize = 11, TextColor = palette.Text, Opacity = 0.7, MaxLines = 1 }
                                        .Assign(out _email),
                                    new SkiaLabel { FontSize = 12, TextColor = palette.Text, Opacity = 0.85, IsVisible = withBio }
                                        .Assign(out _bio),
                                    new SkiaRow
                                    {
                                        Spacing = 4,
                                        Children = new List<SkiaControl>
                                        {
                                            Pill(palette, out _tag1),
                                            Pill(palette, out _tag2),
                                        }
                                    },
                                }
                            }.SetGrid(1, 0),

                            new SkiaStack
                            {
                                Spacing = 4,
                                VerticalOptions = LayoutOptions.Center,
                                HorizontalOptions = LayoutOptions.End,
                                Children = new List<SkiaControl>
                                {
                                    new SkiaShape
                                    {
                                        CornerRadius = 10,
                                        Padding = new Thickness(9, 3),
                                        HorizontalOptions = LayoutOptions.End,
                                        Children = new List<SkiaControl>
                                        {
                                            new SkiaLabel { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Colors.White }
                                                .Assign(out _score),
                                        }
                                    }.Assign(out _scorePill),
                                    new SkiaLabel { FontSize = 10, TextColor = palette.Text, Opacity = 0.75, HorizontalOptions = LayoutOptions.End }
                                        .Assign(out _department),
                                    new SkiaRow
                                    {
                                        Spacing = 5,
                                        HorizontalOptions = LayoutOptions.End,
                                        Children = new List<SkiaControl>
                                        {
                                            new SkiaShape { Type = ShapeType.Circle, WidthRequest = 8, HeightRequest = 8, VerticalOptions = LayoutOptions.Center }
                                                .Assign(out _dot),
                                            new SkiaLabel { FontSize = 10, TextColor = palette.Text, VerticalOptions = LayoutOptions.Center }
                                                .Assign(out _status),
                                        }
                                    },
                                }
                            }.SetGrid(2, 0),
                        }
                    }
                    .WithColumnDefinitions("Auto,*,Auto")
                    .WithRowDefinitions("Auto"),
                }
            },
        };
    }

    /// <summary>Placeholders drawn (a row with nothing to show yet), counted for the blank-row probe.</summary>
    public static int Placeholders;

    /// <summary>Rows drawn (with a picture or a placeholder), counted for the blank-row probe.</summary>
    public static int Rendered;

    // per-scroll breakdown: measures and draw time of rows on the render thread
    private static int _measures;
    private static long _measureTicks, _renderTicks;
    static RichRowCell() => ListProbe.ScrollStarting += () => { _measures = 0; _measureTicks = 0; _renderTicks = 0; };

    public static string Breakdown() => FormattableString.Invariant(
        $"rowMeasures={_measures} rowMeasureMs={_measureTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0} rowDrawMs={_renderTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0}");

    // per-frame events for the long-frame report: work done on the render thread, bakes elsewhere
    public static int RtMeasures, RtBinds, Bakes, PlaceholdersInFrame, CreatedInScroll, DisposedInScroll;

    public override void OnDisposing()
    {
        if (ListProbe.Diag && ListProbe.RenderClockOn) Interlocked.Increment(ref DisposedInScroll);
        base.OnDisposing();
    }

    // .NET bytes allocated during the scroll, by kind of work (each counted on the thread that did it)
    public static long AllocMeasure, AllocBind, AllocBake;
    static RichRowCell2Reset _reset = new();
    sealed class RichRowCell2Reset { public RichRowCell2Reset() => ListProbe.ScrollStarting += () => { AllocMeasure = AllocBind = AllocBake = 0; CreatedInScroll = DisposedInScroll = 0; }; }

    public static string Allocations() => FormattableString.Invariant(
        $"created={CreatedInScroll} disposed={DisposedInScroll} allocMB measure={AllocMeasure / 1048576.0:0.0} bind={AllocBind / 1048576.0:0.0} bake={AllocBake / 1048576.0:0.0}");

    public static string TakeFrameEvents()
    {
        var m = Interlocked.Exchange(ref RtMeasures, 0); var b = Interlocked.Exchange(ref RtBinds, 0); var k = Interlocked.Exchange(ref Bakes, 0);
        return (m > 0 ? $"rtMeasure={m} " : "") + (b > 0 ? $"rtBind={b} " : "") + (k > 0 ? $"bakes={k} " : "");
    }

    public override ScaledSize OnMeasuring(float widthConstraint, float heightConstraint, float scale)
    {
        if (!ListProbe.Diag)
            return base.OnMeasuring(widthConstraint, heightConstraint, scale);
        if (Environment.CurrentManagedThreadId == ListProbe.RenderThreadId) Interlocked.Increment(ref RtMeasures);
        var t = System.Diagnostics.Stopwatch.GetTimestamp();
        var a0 = GC.GetAllocatedBytesForCurrentThread();
        var r = base.OnMeasuring(widthConstraint, heightConstraint, scale);
        if (ListProbe.RenderClockOn) Interlocked.Add(ref AllocMeasure, GC.GetAllocatedBytesForCurrentThread() - a0);
        if (ListProbe.RenderClockOn) { Interlocked.Increment(ref _measures); Interlocked.Add(ref _measureTicks, System.Diagnostics.Stopwatch.GetTimestamp() - t); }
        return r;
    }

    public override void Render(DrawingContext context)
    {
        if (ListProbe.CountRows) Interlocked.Increment(ref Rendered);
        if (!ListProbe.Diag)
        {
            base.Render(context);
            return;
        }
        if (Environment.CurrentManagedThreadId != ListProbe.RenderThreadId) Interlocked.Increment(ref Bakes);
        var t = System.Diagnostics.Stopwatch.GetTimestamp();
        var a1 = GC.GetAllocatedBytesForCurrentThread();
        base.Render(context);
        if (ListProbe.RenderClockOn && Environment.CurrentManagedThreadId != ListProbe.RenderThreadId) Interlocked.Add(ref AllocBake, GC.GetAllocatedBytesForCurrentThread() - a1);
        if (ListProbe.RenderClockOn) Interlocked.Add(ref _renderTicks, System.Diagnostics.Stopwatch.GetTimestamp() - t);
    }

    public override void DrawPlaceholder(DrawingContext context)
    {
        if (ListProbe.CountRows) Interlocked.Increment(ref Placeholders);
        if (ListProbe.Diag) Interlocked.Increment(ref PlaceholdersInFrame);
        base.DrawPlaceholder(context);
    }

    private static SkiaShape Pill(RowPalette palette, out SkiaLabel label) => new SkiaShape
    {
        CornerRadius = 9,
        Padding = new Thickness(7, 2),
        BackgroundColor = palette.Pill,
        Children = new List<SkiaControl>
        {
            new SkiaLabel { FontSize = 10, TextColor = palette.OnPill }.Assign(out label),
        }
    };

    protected override void SetContent(object ctx)
    {
        if (!ListProbe.Diag)
        {
            base.SetContent(ctx);
            SetRow(ctx);
            return;
        }
        if (Environment.CurrentManagedThreadId == ListProbe.RenderThreadId) Interlocked.Increment(ref RtBinds);
        var a2 = GC.GetAllocatedBytesForCurrentThread();
        base.SetContent(ctx);
        try { SetRow(ctx); } finally { if (ListProbe.RenderClockOn) Interlocked.Add(ref AllocBind, GC.GetAllocatedBytesForCurrentThread() - a2); }
    }

    void SetRow(object ctx)
    {
        if (ctx is not BenchmarkItem item)
            return;

        _avatar.BackgroundColor = item.AvatarColor;
        _initials.Text = item.Initials;
        _title.Text = item.Title;
        _email.Text = item.Email;
        if (_bio.IsVisible)
            _bio.Text = item.Bio;
        _tag1.Text = item.Tag1;
        _tag2.Text = item.Tag2;
        _scorePill.BackgroundColor = item.ScoreColor;
        _score.Text = item.ScoreText;
        _department.Text = item.Department;
        _dot.BackgroundColor = item.StatusColor;
        _status.Text = item.StatusLabel;
    }
}
