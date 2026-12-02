using System.Collections.ObjectModel;
using System.Diagnostics;
using Microsoft.AspNetCore.Components;

namespace ListBench.Web;

/// <summary>
/// The 10k-row list benchmark on the web: the same rows as the app (from the HorusStudio Material Design Controls
/// sample benchmark by Seba Cabrera), even (MeasureFirst) or uneven (MeasureVisible), recycled cells. It opens the 10k list
/// to scroll by hand. With ?bench=list it binds a new 10k list 6 times (rows on screen after each), then scrolls 20000 pt
/// in 5 s by steps and logs frames, all as "WEBBENCH" console lines. Query: ?bench=list&rows=uneven&cache=Image|Operations|GPU.
/// </summary>
public partial class MainPage
{
    [Inject] NavigationManager Nav { get; set; } = default!;

    private SkiaControl _content = default!;
    private readonly Color _background = Color.Parse("#141218");
    private readonly GesturesMode _gestures = GesturesMode.Lock;

    private SkiaScroll _scroll = default!;
    private SkiaStack _list = default!;
    private object? _shownItems;
    private bool _uneven;
    private SkiaCacheType _cache = SkiaCacheType.GPU; // no background thread in the browser: GPU rows win there; ?cache=Image to compare

    protected override void OnInitialized()
    {
        var query = new Uri(Nav.Uri).Query;
        _uneven = query.Contains("rows=uneven");
        var cacheName = System.Text.RegularExpressions.Regex.Match(query, "cache=(\\w+)").Groups[1].Value;
        if (Enum.TryParse<SkiaCacheType>(cacheName, out var cache))
            _cache = cache;
        _content = CreateContent();
        _ = query.Contains("bench=list") ? RunAsync() : ShowAsync();
    }

    private async Task ShowAsync()
    {
        while (_scroll.Superview is not DrawnView)
            await Task.Delay(50);
        _list.ItemsSource = new ObservableCollection<WebItem>(WebItem.Generate(10000, 0));
    }

    private SkiaControl CreateContent() => new SkiaScroll
    {
        HorizontalOptions = LayoutOptions.Fill,
        VerticalOptions = LayoutOptions.Fill,
        Content = new SkiaStack
        {
            Spacing = 0,
            RecyclingTemplate = RecyclingTemplate.Enabled,
            MeasureItemsStrategy = _uneven ? MeasuringStrategy.MeasureVisible : MeasuringStrategy.MeasureFirst,
            ItemTemplate = new DataTemplate(() => new WebRow(_uneven, _cache)),
        }
        .WhenItemsSourceChangesApplied(me =>
        {
            _shownItems = me.ItemsSource;
            // raised after the frame that shows the new items
            if (_rowsShown != null && me.ItemsSource is ICollection<WebItem> { Count: > 0 })
                _rowsShown.TrySetResult(Stopwatch.GetTimestamp());
        })
        .Assign(out _list)
    }.Assign(out _scroll);

    // ---- protocol -------------------------------------------------------------------------------------

    static double Ms(long a, long b) => (b - a) * 1000.0 / Stopwatch.Frequency;

    private readonly List<double> _frameGaps = new();
    private readonly List<double> _frameBusy = new();
    private long _frameStart, _lastFrameEnd;
    private bool _clockOn;
    private TaskCompletionSource<long>? _rowsShown;

    private async Task RunAsync()
    {
        while (_scroll.Superview is not DrawnView)
            await Task.Delay(50);
        var canvas = (DrawnView)_scroll.Superview;
        canvas.WillDraw += (_, _) => _frameStart = Stopwatch.GetTimestamp();
        canvas.WasDrawn += (_, _) =>
        {
            var now = Stopwatch.GetTimestamp();
            if (_clockOn && _lastFrameEnd != 0)
            {
                _frameGaps.Add(Ms(_lastFrameEnd, now));
                _frameBusy.Add(Ms(_frameStart, now));
            }
            _lastFrameEnd = now;
        };
        await Task.Delay(1500);

        Console.WriteLine($"WEBBENCH start rows={(_uneven ? "uneven" : "even")} cache={_cache}");
        var loads = new List<double>();
        for (var run = 0; run < 6; run++)
        {
            _list.ItemsSource = new ObservableCollection<WebItem>();
            await Task.Delay(400);
            var items = new ObservableCollection<WebItem>(WebItem.Generate(10000, run));
            _rowsShown = new TaskCompletionSource<long>();
            var t0 = Stopwatch.GetTimestamp();
            _list.ItemsSource = items;
            canvas.Update();
            var shown = await _rowsShown.Task;
            _rowsShown = null;
            loads.Add(Ms(t0, shown));
            Console.WriteLine(FormattableString.Invariant($"WEBBENCH rows run={run + 1} ms={loads[^1]:0.0}"));
            await Task.Delay(800);
        }

        await Task.Delay(1500);
        WebRow.Placeholders = 0;
        WebRow.Drawn = 0;
        _frameGaps.Clear();
        _frameBusy.Clear();
        _lastFrameEnd = 0;
        _clockOn = true;
        var done = new TaskCompletionSource();
        double last = 0;
        var animator = new RangeAnimator(_scroll);
        animator.Start(y => { _scroll.ViewportOffsetY -= (float)(y - last); last = y; }, 0, 20000, 5000, Easing.Linear);
        await Task.Delay(5200);
        _clockOn = false;

        var gaps = _frameGaps.OrderBy(g => g).ToList();
        var busy = _frameBusy.OrderBy(g => g).ToList();
        double At(List<double> s, double q) => s.Count == 0 ? 0 : s[Math.Min(s.Count - 1, (int)(q * s.Count))];
        var median = At(gaps, 0.5);
        var warm = loads.Skip(1).OrderBy(x => x).ToList();
        Console.WriteLine(FormattableString.Invariant(
            $"WEBBENCH result rows={(_uneven ? "uneven" : "even")} cache={_cache} coldLoad={loads[0]:0} warmLoadMedian={At(warm, 0.5):0} frames={gaps.Count} median={median:0.0} p95={At(gaps, 0.95):0.0} p99={At(gaps, 0.99):0.0} long={gaps.Count(g => g > median * 1.5)} busyP50={At(busy, 0.5):0.0} busyP99={At(busy, 0.99):0.0} blankRows={(WebRow.Drawn > 0 ? WebRow.Placeholders * 100.0 / WebRow.Drawn : 0):0.0}% managedMB={GC.GetTotalMemory(false) / 1048576.0:0}"));
        Console.WriteLine("WEBBENCH done");
    }
}

/// <summary>One person, seeded so every build sees the same data.</summary>
public sealed class WebItem
{
    static readonly string[] First = { "James", "Olivia", "Ethan", "Emma", "Liam", "Ava", "Noah", "Sophia", "Mason", "Isabella", "Lucas", "Mia" };
    static readonly string[] Last = { "Bennett", "Carter", "Mitchell", "Harrison", "Brooks", "Sullivan", "Parker", "Hayes", "Coleman", "Foster" };
    static readonly string[] Depts = { "Engineering", "Engineering", "Sales", "Marketing", "Design", "Finance", "HR" };
    static readonly string[][] Tags = { new[] { "senior", "backend" }, new[] { "remote", "fulltime" }, new[] { "junior", "frontend" }, new[] { "lead", "mobile" } };
    static readonly string[] Bios =
    {
        "Ships features.",
        "Owns the release pipeline and keeps the build green across every platform we support.",
        "Leads the mobile guild. Mentors new hires, reviews most pull requests and writes the internal style guide for the apps.",
        "Data person. Builds dashboards, cleans pipelines, answers the questions nobody else can, and still finds time to run the monthly knowledge-sharing session for the whole department.",
        "Remote since 2019.",
        "Designs the onboarding flow and tests every screen with real users before it ships.",
    };
    static readonly string[] Avatars = { "#5E35B1", "#00897B", "#C2185B", "#1E88E5", "#F4511E", "#43A047", "#6D4C41", "#3949AB" };

    public string Name = "", Initials = "", Email = "", Department = "", Tag1 = "", Tag2 = "", Score = "", Status = "", Bio = "";
    public Color Avatar = Colors.Gray, ScoreColor = Colors.Gray, StatusColor = Colors.Gray;

    public static IEnumerable<WebItem> Generate(int count, int run)
    {
        var rng = new Random(42);
        for (var i = 0; i < count; i++)
        {
            var f = First[rng.Next(First.Length)]; var l = Last[rng.Next(Last.Length)];
            var score = rng.Next(0, 101); var active = rng.NextDouble() > 0.22; var tags = Tags[rng.Next(Tags.Length)];
            yield return new WebItem
            {
                Name = $"{f} {l}", Initials = $"{f[0]}{l[0]}", Email = $"{f}.{l}{i % 97}@acme.io".ToLowerInvariant(),
                Department = Depts[rng.Next(Depts.Length)], Tag1 = tags[0], Tag2 = tags[1], Score = score.ToString(),
                Status = active ? "Active" : "Inactive", Bio = Bios[(i + run) % Bios.Length],
                Avatar = Color.Parse(Avatars[i % Avatars.Length]),
                ScoreColor = Color.Parse(score >= 75 ? "#2E7D32" : score >= 40 ? "#EF6C00" : "#B3261E"),
                StatusColor = Color.Parse(active ? "#2E7D32" : "#79747E"),
            };
        }
    }
}

/// <summary>The rich row of the app, drawn: avatar, name, email, optional bio, tag pills, score pill, department, status.</summary>
public sealed class WebRow : SkiaDynamicDrawnCell
{
    public static int Placeholders, Drawn;
    static readonly Color Surface = Color.Parse("#36343B"), Text = Colors.White, Pill = Color.Parse("#4A4458"), OnPill = Color.Parse("#E8DEF8");

    private SkiaShape _avatar = default!, _scorePill = default!, _dot = default!;
    private SkiaLabel _initials = default!, _title = default!, _email = default!, _bio = default!, _tag1 = default!, _tag2 = default!, _score = default!, _dept = default!, _status = default!;

    public WebRow(bool withBio, SkiaCacheType cache)
    {
        HorizontalOptions = LayoutOptions.Fill;
        Padding = new Thickness(16, 4);
        UseCache = cache;
        Children = new List<SkiaControl>
        {
            new SkiaShape
            {
                CornerRadius = 14, BackgroundColor = Surface, HorizontalOptions = LayoutOptions.Fill, Padding = new Thickness(12, 10),
                Children = new List<SkiaControl>
                {
                    new SkiaGrid
                    {
                        ColumnSpacing = 12,
                        Children = new List<SkiaControl>
                        {
                            new SkiaShape
                            {
                                Type = ShapeType.Circle, WidthRequest = 44, HeightRequest = 44, VerticalOptions = LayoutOptions.Center,
                                Children = new List<SkiaControl> { new SkiaLabel { FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Colors.White }.Center().Assign(out _initials) }
                            }.Assign(out _avatar).SetGrid(0, 0),
                            new SkiaStack
                            {
                                Spacing = 3, VerticalOptions = LayoutOptions.Center,
                                Children = new List<SkiaControl>
                                {
                                    new SkiaLabel { FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Text, MaxLines = 1 }.Assign(out _title),
                                    new SkiaLabel { FontSize = 11, TextColor = Text, Opacity = 0.7, MaxLines = 1 }.Assign(out _email),
                                    new SkiaLabel { FontSize = 12, TextColor = Text, Opacity = 0.85, IsVisible = withBio }.Assign(out _bio),
                                    new SkiaRow { Spacing = 4, Children = new List<SkiaControl> { Tag(out _tag1), Tag(out _tag2) } },
                                }
                            }.SetGrid(1, 0),
                            new SkiaStack
                            {
                                Spacing = 4, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.End,
                                Children = new List<SkiaControl>
                                {
                                    new SkiaShape { CornerRadius = 10, Padding = new Thickness(9, 3), HorizontalOptions = LayoutOptions.End,
                                        Children = new List<SkiaControl> { new SkiaLabel { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Colors.White }.Assign(out _score) } }.Assign(out _scorePill),
                                    new SkiaLabel { FontSize = 10, TextColor = Text, Opacity = 0.75, HorizontalOptions = LayoutOptions.End }.Assign(out _dept),
                                    new SkiaRow { Spacing = 5, HorizontalOptions = LayoutOptions.End, Children = new List<SkiaControl>
                                    {
                                        new SkiaShape { Type = ShapeType.Circle, WidthRequest = 8, HeightRequest = 8, VerticalOptions = LayoutOptions.Center }.Assign(out _dot),
                                        new SkiaLabel { FontSize = 10, TextColor = Text, VerticalOptions = LayoutOptions.Center }.Assign(out _status),
                                    } },
                                }
                            }.SetGrid(2, 0),
                        }
                    }.WithColumnDefinitions("Auto,*,Auto").WithRowDefinitions("Auto"),
                }
            },
        };
    }

    static SkiaShape Tag(out SkiaLabel label) => new SkiaShape
    {
        CornerRadius = 9, Padding = new Thickness(7, 2), BackgroundColor = Pill,
        Children = new List<SkiaControl> { new SkiaLabel { FontSize = 10, TextColor = OnPill }.Assign(out label) }
    };

    public override void DrawPlaceholder(DrawingContext context) { Placeholders++; base.DrawPlaceholder(context); }

    public override void Render(DrawingContext context) { Drawn++; base.Render(context); }

    protected override void SetContent(object ctx)
    {
        base.SetContent(ctx);
        if (ctx is not WebItem item) return;
        _avatar.BackgroundColor = item.Avatar; _initials.Text = item.Initials; _title.Text = item.Name; _email.Text = item.Email;
        if (_bio.IsVisible) _bio.Text = item.Bio;
        _tag1.Text = item.Tag1; _tag2.Text = item.Tag2; _scorePill.BackgroundColor = item.ScoreColor; _score.Text = item.Score;
        _dept.Text = item.Department; _dot.BackgroundColor = item.StatusColor; _status.Text = item.Status;
    }
}
