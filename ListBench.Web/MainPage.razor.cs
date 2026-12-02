using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Input;
using DrawnUi.Models;
using ListBench.Models;
using Microsoft.AspNetCore.Components;

namespace ListBench.Web;

/// <summary>
/// The Blazor twin of the list bench, the same app as the Rust and Flutter twins: a menu of four checks; a check is an
/// app bar, the result of the last run with the Run benchmark button (or the feed's status line) and the 10k list.
/// Page address: ?bench=view|list|loadmore&amp;rows=even|uneven opens a check at launch (view: one cold run; list: the
/// hands-free protocol, 1 cold + 14 warm runs then one scroll; loadmore: the feed, watching 12 s of flings the host
/// sends), logged as "LISTBENCH" console lines: moments ("mark") the host lines up with the frames the phone presented
/// (dev/measure.sh). ?diag=1 adds the in-app frame clock. ?cache=Image|Operations|GPU picks the row cache (GPU by
/// default: the browser has no background thread to draw Image rows ahead).
/// </summary>
public partial class MainPage
{
    [Inject] NavigationManager Nav { get; set; } = default!;

    private enum Mode { List, LoadMore }

    private const int WarmRuns = 14;
    private const double HumanPauseMs = 1200;
    private const double ScrollDistance = 20_000; // points, about 250 rich rows
    private const double ScrollMs = 5_000;
    private const int PageSize = 50;
    private const int RowsAhead = 20;
    private const int NetworkWaitMs = 800;
    private const double WatchMs = 12_000;

    // Material icons as BenchFlutter draws them (glyphs of Flutter's MaterialIcons-Regular font, 512 units).
    private const string IconViewAgenda = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M405 277H107C83 277 64 297 64 320V405C64 429 83 448 107 448H405C429 448 448 429 448 405V320C448 297 429 277 405 277ZM405 405H107V320H405V405ZM405 64H107C83 64 64 83 64 107V192C64 215 83 235 107 235H405C429 235 448 215 448 192V107C448 83 429 64 405 64ZM405 192H107V107H405V192Z"/></svg>""";
    private const string IconNotes = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M64 384H320V341H64V384ZM64 128V171H448V128H64ZM64 277H448V235H64V277Z"/></svg>""";
    private const string IconDynamicFeed = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M171 171H128V320C128 343 147 363 171 363H363V320H171V171ZM427 64H256C233 64 213 83 213 107V235C213 258 233 277 256 277H427C450 277 469 258 469 235V107C469 83 450 64 427 64ZM427 235H256V149H427V235ZM85 256H43V405C43 429 62 448 85 448H277V405H85V256Z"/></svg>""";
    private const string IconPlaylistAdd = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M299 213H64V256H299V213ZM299 128H64V171H299V128ZM384 299V213H341V299H256V341H341V427H384V341H469V299H384ZM64 341H213V299H64V341Z"/></svg>""";
    private const string IconChevronRight = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M213 128 183 158 281 256 183 354 213 384 341 256 213 128Z"/></svg>""";
    private const string IconArrowBack = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path d="M427 235H167L286 115L256 85L85 256L256 427L286 397L167 277H427V235Z"/></svg>""";

    private SkiaControl _content = default!;
    private readonly Color _background = Theme.Page;
    private readonly GesturesMode _gestures = GesturesMode.Lock;

    private SkiaCacheType _cache = SkiaCacheType.GPU;
    private Mode _mode;
    private bool _uneven, _fromMenu;
    private int _session; // a new check, or back to the menu, ends whatever the previous one still had running

    private SkiaLayout _menu = default!, _benchHost = default!;
    private SkiaScroll _scroll = default!;
    private SkiaLayout _list = default!;
    private SkiaShape _runButton = default!;
    private SkiaLabel _total = default!, _runLabel = default!, _throughput = default!, _phases = default!, _runText = default!, _status = default!;

    private ObservableCollection<BenchmarkItem> _items = new();
    private List<BenchmarkItem> _all = new();
    private bool _loading, _revealing, _pageBusy;
    private int _runs, _pages;
    private long _bindAt, _bindNs, _frameStartNs;
    private double _lastRowsMs;

    // frame clock: gap between drawn frames and the time each frame took, while on
    private readonly List<double> _gaps = new(2048), _busy = new(2048);
    private long _frameStart, _lastFrameEnd;
    private bool _clockOn, _diag;
    private double _atEndMs;
    private int _binds0;

    private bool Idle => !_loading && !_revealing;

    protected override void OnInitialized()
    {
        var query = new Uri(Nav.Uri).Query;
        string Param(string name) => System.Text.RegularExpressions.Regex.Match(query, name + "=(\\w+)").Groups[1].Value;
        if (Enum.TryParse<SkiaCacheType>(Param("cache"), true, out var cache))
            _cache = cache;
        _diag = Param("diag") != "";
        _content = CreateContent();
        _ = StartAsync(Param("bench"), Param("rows") == "uneven");
    }

    private async Task StartAsync(string bench, bool uneven)
    {
        while (_menu.Superview is not DrawnView)
            await Task.Delay(50);
        var canvas = (DrawnView)_menu.Superview;
        // the start of each frame, for the "rows" mark: the frame that shows the new rows
        canvas.WillDraw += (_, _) => _frameStartNs = NowNs();
        if (_diag)
        {
            canvas.WillDraw += (_, _) => _frameStart = Stopwatch.GetTimestamp();
            canvas.WasDrawn += (_, _) => FrameDrawn();
        }

        switch (bench)
        {
            case "view": Open(Mode.List, uneven, false); break;
            case "list": Open(Mode.List, uneven, false); await ListProtocolAsync(_session); break;
            case "loadmore": Open(Mode.LoadMore, uneven, false); await FeedProtocolAsync(_session); break;
        }
    }

    // ---- screens ----------------------------------------------------------------------------------

    private SkiaControl CreateContent() => new SkiaLayer
    {
        BackgroundColor = Theme.Page,
        Children = new List<SkiaControl>
        {
            CreateMenu().Assign(out _menu),
            new SkiaLayer { IsVisible = false }.Assign(out _benchHost),
        }
    }.OnKeyDown((me, key) =>
    {
        if (key == InputKey.Escape && _fromMenu && _benchHost.IsVisible)
            Back();
    });

    /// <summary>The app bar of BenchFlutter: 56 points, the title at 16 points, or at 72 after a back arrow.</summary>
    private SkiaControl AppBar(string title, bool back) => new SkiaLayout
    {
        HorizontalOptions = LayoutOptions.Fill,
        HeightRequest = 56,
        Children = new List<SkiaControl>
        {
            new SkiaLabel(title)
            {
                FontSize = 22, TextColor = Theme.OnSurface, Padding = new Thickness(16, 0), TranslationX = back ? 56 : 0,
                VerticalTextAlignment = TextAlignment.Center, InputTransparent = true,
            }.Fill(),
            new SkiaSvg
            {
                SvgString = IconArrowBack, TintColor = Theme.OnSurface, WidthRequest = 24, HeightRequest = 24,
                Margin = new Thickness(16, 0, 0, 0), VerticalOptions = LayoutOptions.Center, IsVisible = back,
            }
            .WithAccessibilityButton("Back")
            .OnHovered((me, on) => me.Opacity = on ? 0.75 : 1)
            .OnTapped(me => Back()),
        }
    };

    /// <summary>BenchFlutter's menu: intro line, then one filled card per check (avatar with icon, title, subtitle, chevron).</summary>
    private SkiaLayout CreateMenu() => new SkiaStack
    {
        Spacing = 0,
        VerticalOptions = LayoutOptions.Fill,
        Children = new List<SkiaControl>
        {
            AppBar("Benchmarks DrawnUI", false),
            new SkiaStack
            {
                Spacing = 0, Padding = new Thickness(16),
                Children = new List<SkiaControl>
                {
                    new SkiaLabel("10,000 rows, same data and look in DrawnUI and Flutter.")
                    {
                        FontSize = 14, TextColor = Colors.White, Opacity = 0.75, LineHeight = Theme.BodyMediumLine,
                        CharacterSpacing = Theme.BodyMediumSpacing, Margin = new Thickness(0, 0, 0, 16),
                    }.FillX(),
                    new SkiaStack
                    {
                        Spacing = 10,
                        AccessibilityRole = Aria.RoleList,
                        Children = new List<SkiaControl>
                        {
                            MenuCard("Even rows", "Every row same height", IconViewAgenda, Mode.List, false),
                            MenuCard("Uneven rows", "A bio of 1 to 4 lines", IconNotes, Mode.List, true),
                            MenuCard("Load more", "Endless feed, 50-row pages", IconDynamicFeed, Mode.LoadMore, false),
                            MenuCard("Load more, uneven", "Endless feed with bios", IconPlaylistAdd, Mode.LoadMore, true),
                        }
                    },
                }
            },
        }
    };

    private SkiaControl MenuCard(string title, string subtitle, string icon, Mode mode, bool uneven) => new SkiaShape
    {
        CornerRadius = 12, BackgroundColor = Theme.Header, HeightRequest = 84, Padding = new Thickness(16, 0),
        HorizontalOptions = LayoutOptions.Fill,
        Children = new List<SkiaControl>
        {
            new SkiaLayer
            {
                VerticalOptions = LayoutOptions.Fill,
                Children = new List<SkiaControl>
                {
                    new SkiaShape
                    {
                        Type = ShapeType.Circle, WidthRequest = 40, HeightRequest = 40, BackgroundColor = Theme.PrimaryContainer,
                        VerticalOptions = LayoutOptions.Center,
                        Children = new List<SkiaControl>
                        {
                            new SkiaSvg { SvgString = icon, TintColor = Theme.Primary, WidthRequest = 24, HeightRequest = 24 }.Center(),
                        }
                    },
                    new SkiaStack
                    {
                        Spacing = 0, Margin = new Thickness(56, 0, 40, 0), VerticalOptions = LayoutOptions.Center,
                        Children = new List<SkiaControl>
                        {
                            new SkiaLabel(title)
                            {
                                FontSize = 16, FontFamily = "RobotoMedium", TextColor = Theme.OnSurface, MaxLines = 1,
                                LineHeight = Theme.BodyLargeLine, CharacterSpacing = Theme.BodyLargeSpacing,
                            },
                            new SkiaLabel(subtitle)
                            {
                                FontSize = 14, TextColor = Theme.OnSurfaceVariant, MaxLines = 1,
                                LineHeight = Theme.BodyMediumLine, CharacterSpacing = Theme.BodyMediumSpacing,
                            },
                        }
                    },
                    new SkiaSvg
                    {
                        SvgString = IconChevronRight, TintColor = Theme.OnSurfaceVariant, WidthRequest = 24, HeightRequest = 24,
                        HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center,
                    },
                }
            },
        }
    }
    .WithAccessibilityButton(title)
    .OnHovered((me, on) => me.BackgroundColor = on ? Theme.HeaderHover : Theme.Header)
    .OnTapped(me => Open(mode, uneven, true));

    private SkiaControl CreateBench() => new SkiaGrid
    {
        RowSpacing = 0,
        VerticalOptions = LayoutOptions.Fill,
        Children = new List<SkiaControl>
        {
            AppBar(Title(), _fromMenu).WithRow(0),
            StatsHeader().WithRow(1),
            new SkiaScroll
            {
                VerticalOptions = LayoutOptions.Fill,
                HorizontalOptions = LayoutOptions.Fill,
                LoadMoreCommand = _mode == Mode.LoadMore ? new Command(() => _ = LoadPageAsync(_session)) : null,
                LoadMoreOffset = 1600, // until rows are measured
                Content = new SkiaStack
                {
                    Spacing = 0,
                    RecyclingTemplate = RecyclingTemplate.Enabled,
                    // even rows: every row has the height of the first one; uneven rows are measured as they come
                    MeasureItemsStrategy = _uneven ? MeasuringStrategy.MeasureVisible : MeasuringStrategy.MeasureFirst,
                    ItemTemplate = new DataTemplate(() => new BenchRow(_uneven, _cache)),
                }
                .WhenItemsSourceChangesApplied(RowsApplied)
                .Assign(out _list),
            }.Assign(out _scroll).WithRow(2),
        }
    }.WithRowDefinitions("Auto,Auto,*");

    private string Title() => (_mode, _uneven) switch
    {
        (Mode.List, false) => "DrawnUI, even rows",
        (Mode.List, true) => "DrawnUI, uneven rows",
        (Mode.LoadMore, false) => "DrawnUI, load more",
        _ => "DrawnUI, load more, uneven",
    };

    /// <summary>
    /// Result of the last run and the run button, as the bench's StatsHeader (one fixed height: the list gets the same
    /// room whatever the numbers say); the feed has a one-line status there instead.
    /// </summary>
    private SkiaControl StatsHeader() => new SkiaLayout
    {
        HorizontalOptions = LayoutOptions.Fill,
        Children = new List<SkiaControl>
        {
            new SkiaShape
            {
                CornerRadius = 16, BackgroundColor = Theme.Header, Margin = new Thickness(16, 8), Padding = new Thickness(16, 12),
                HeightRequest = 166, HorizontalOptions = LayoutOptions.Fill, IsVisible = _mode == Mode.List,
                Children = new List<SkiaControl>
                {
                    new SkiaStack
                    {
                        Spacing = 4,
                        Children = new List<SkiaControl>
                        {
                            new SkiaRow
                            {
                                Spacing = 8,
                                Children = new List<SkiaControl>
                                {
                                    HeaderText("—", 28, "RobotoBold").Assign(out _total),
                                    HeaderText("", 12).WithMargin(0, 0, 0, 3).EndY().Assign(out _runLabel),
                                }
                            },
                            HeaderText("tap Run benchmark", 12).Assign(out _throughput),
                            HeaderText("JSON — · LINQ — · Dates — · Bind —", 12, opacity: 0.8).Assign(out _phases),
                            // BenchFlutter's FilledButton: a pill 40 points tall, grayed while a run is going
                            new SkiaShape
                            {
                                CornerRadius = 20, HeightRequest = 40, BackgroundColor = Theme.Primary, HorizontalOptions = LayoutOptions.Fill,
                                Margin = new Thickness(0, 12, 0, 0), // FilledButton's 48-point tap target around its 40-point pill
                                Children = new List<SkiaControl>
                                {
                                    new SkiaLabel("Run benchmark")
                                    {
                                        FontSize = 14, FontFamily = "RobotoMedium", CharacterSpacing = Theme.LabelLargeSpacing, TextColor = Theme.OnPrimary,
                                    }.Center().Assign(out _runText),
                                }
                            }
                            .WithAccessibilityButton("Run benchmark")
                            .OnHovered((me, on) => { if (Idle) me.BackgroundColor = on ? Theme.PrimaryHover : Theme.Primary; })
                            .OnTapped(me => _ = RunAsync(_session))
                            .Assign(out _runButton),
                        }
                    },
                }
            },
            // the feed's status line, as LoadMorePage.cs: 13 points, one line, 20 points tall
            new SkiaLabel("loading data…")
            {
                FontSize = 13, TextColor = Colors.White, CharacterSpacing = Theme.BodyMediumSpacing, Margin = new Thickness(16, 8),
                HeightRequest = 20, MaxLines = 1, VerticalTextAlignment = TextAlignment.Center, IsVisible = _mode == Mode.LoadMore,
            }.Assign(out _status),
        }
    };

    private static SkiaLabel HeaderText(string text, double size, string font = null, double opacity = 1) => new(text)
    {
        FontSize = size, FontFamily = font ?? "Roboto", TextColor = Colors.White, Opacity = opacity, MaxLines = 1,
        LineHeight = Theme.BodyMediumLine, CharacterSpacing = Theme.BodyMediumSpacing,
    };

    // ---- navigation --------------------------------------------------------------------------------

    /// <summary>Opens a check as a fresh page (BenchFlutter pushes a new page) and starts its first, cold run.</summary>
    private void Open(Mode mode, bool uneven, bool fromMenu)
    {
        _session++;
        _mode = mode;
        _uneven = uneven;
        _fromMenu = fromMenu;
        _loading = _revealing = _pageBusy = false;
        _runs = _pages = 0;
        _bindAt = 0;
        _items = new();
        _all = new();
        _benchHost.ClearChildren();
        _benchHost.AddSubView(CreateBench());
        _menu.IsVisible = false;
        _benchHost.IsVisible = true;
        _ = RunAsync(_session);
    }

    /// <summary>Back to the menu; a run still on its way is dropped.</summary>
    private void Back()
    {
        _session++;
        _clockOn = false;
        _benchHost.IsVisible = false;
        _benchHost.ClearChildren();
        _menu.IsVisible = true;
    }

    // ---- one run ----------------------------------------------------------------------------------

    /// <summary>One run of the benchmark: the list empties (it blinks, as in the bench), phases 1-3, then the bind.</summary>
    private async Task RunAsync(int session)
    {
        if (!Idle)
            return;
        _loading = true;
        if (_mode == Mode.List)
        {
            SetRunEnabled(false);
            _phases.Text = "JSON … · LINQ … · Dates … · Bind …";
            _total.Text = "…";
            _throughput.Text = "running";
            _list.ItemsSource = _items = new ObservableCollection<BenchmarkItem>();
        }
        await Task.Delay(1); // the page shows the empty list before the work holds the only thread
        if (session != _session)
            return;

        var r = BenchData.Run();

        // phase 4: bind
        var sw = Stopwatch.StartNew();
        if (_mode == Mode.List)
        {
            _items = new ObservableCollection<BenchmarkItem>(r.Items);
            _bindAt = Stopwatch.GetTimestamp();
            _bindNs = NowNs();
            _list.ItemsSource = _items;
        }
        else
        {
            _all = r.Items;
            _items = new ObservableCollection<BenchmarkItem>(_all.Take(PageSize));
            _list.ItemsSource = _items;
            _status.Text = $"{_items.Count} rows, first page";
            _ = SetFeedDistanceAsync(session);
        }
        var bind = sw.ElapsedMilliseconds;
        var total = r.Json + r.Linq + r.Dates + bind;
        _runs++;
        var label = _runs == 1 ? "to load data, cold" : $"to load data, warm #{_runs}";
        Log($"result run={_runs} label={label.Replace(' ', '_')} total={total} json={r.Json} linq={r.Linq} dates={r.Dates} bind={bind}");
        _loading = false;
        if (_mode == Mode.LoadMore)
            return;

        _runLabel.Text = label;
        _phases.Text = $"JSON {r.Json} ms · LINQ {r.Linq} ms · Dates {r.Dates} ms · Bind {bind} ms";
        var perSecond = total > 0 ? BenchData.ItemCount * 1000 / total : 0;
        _throughput.Text = string.Create(CultureInfo.InvariantCulture, $"{BenchData.ItemCount:N0} items · {perSecond:N0} items/s");

        // the reveal: the total counts up in 420 ms, ease-out cubic; the button stays gray until it ends
        _revealing = true;
        var reveal = Stopwatch.StartNew();
        double t;
        while ((t = reveal.Elapsed.TotalMilliseconds / 420) < 1)
        {
            if (session != _session)
                return;
            _total.Text = $"{Math.Round(total * (1 - Math.Pow(1 - t, 3)))} ms";
            await Task.Delay(16);
        }
        if (session != _session)
            return;
        _total.Text = $"{total} ms";
        _revealing = false;
        SetRunEnabled(true);
    }

    private void SetRunEnabled(bool on)
    {
        _runButton.BackgroundColor = on ? Theme.Primary : Theme.DisabledFill;
        _runText.TextColor = on ? Theme.OnPrimary : Theme.DisabledText;
    }

    /// <summary>Rows on screen: raised after the frame that shows the new items.</summary>
    private void RowsApplied(SkiaLayout me)
    {
        if (_bindAt == 0 || !ReferenceEquals(me.ItemsSource, _items) || _items.Count == 0)
            return;
        _lastRowsMs = Ms(_bindAt, Stopwatch.GetTimestamp());
        _bindAt = 0;
        // the host takes the first frame presented from the one that showed the rows on
        Mark("bind", _bindNs, $" run={_runs}");
        Mark("rows", _frameStartNs, $" run={_runs}");
        Log(string.Create(CultureInfo.InvariantCulture, $"rows kind=blazor run={_runs} ms={_lastRowsMs:0.0}"));
    }

    // ---- the feed ---------------------------------------------------------------------------------

    /// <summary>The scroll asks for the next page this many rows before the end, from the rows measured so far.</summary>
    private async Task SetFeedDistanceAsync(int session)
    {
        while (_scroll.ContentSize.Units.Height <= 0)
        {
            await Task.Delay(50);
            if (session != _session)
                return;
        }
        _scroll.LoadMoreOffset = (float)(RowsAhead * _scroll.ContentSize.Units.Height / _items.Count);
    }

    /// <summary>The next page of the feed, after the simulated network wait.</summary>
    private async Task LoadPageAsync(int session)
    {
        if (_pageBusy || _all.Count == 0 || _items.Count >= _all.Count)
            return;
        _pageBusy = true;
        Log($"loadmore asked rows={_items.Count}");
        await Task.Delay(NetworkWaitMs);
        if (session != _session)
            return;
        foreach (var item in _all.Skip(_items.Count).Take(PageSize).ToList())
            _items.Add(item);
        _pages++;
        _status.Text = $"{_items.Count} rows, {_pages} pages loaded";
        _pageBusy = false;
    }

    private bool AtEnd() =>
        _pageBusy && _scroll.ViewportOffsetY <= -Math.Max(0, _scroll.ContentSize.Units.Height - _scroll.Viewport.Units.Height) + 1;

    // ---- hands-free protocol ----------------------------------------------------------------------

    private async Task ListProtocolAsync(int session)
    {
        // as the bench: after each run a human pause, then the next one, 1 cold + 14 warm
        while (true)
        {
            while (!Idle || _runs == 0)
                await Task.Delay(50);
            if (_runs > WarmRuns)
                break;
            await Task.Delay((int)HumanPauseMs);
            if (session != _session)
                return;
            await RunAsync(session);
        }

        // 2 s, the "ready" line (the host may reset its frame stats there), 2 s, the scroll
        await Task.Delay(2000);
        Log("scroll ready kind=blazor");
        await Task.Delay(2000);
        if (session != _session)
            return;
        ClockStart();
        double last = 0;
        Mark("scroll-start");
        var animator = new RangeAnimator(_scroll);
        animator.Start(y => { _scroll.ViewportOffsetY -= (float)(y - last); last = y; }, 0, ScrollDistance, (uint)ScrollMs, Easing.Linear);
        await Task.Delay((int)ScrollMs);
        Mark("scroll-end");
        await Task.Delay(50);
        _clockOn = false;
        Log(string.Create(CultureInfo.InvariantCulture, $"scroll kind=blazor {(_diag ? ClockSummary(false) : "")} reload={_lastRowsMs:0.0}"));
        Log("autorun done");
    }

    private async Task FeedProtocolAsync(int session)
    {
        // one run builds the data, then 3 s before the host's flings
        while (!Idle || _runs == 0)
            await Task.Delay(50);
        await Task.Delay(3000);
        if (session != _session)
            return;
        Log("scroll ready kind=blazor");
        ClockStart();
        // the host scores frame gaps only while the list moves, and adds up the time it sits at its end
        Mark("watch-start");
        var watch = Stopwatch.StartNew();
        bool wasMoving = false, wasAtEnd = false;
        while (watch.Elapsed.TotalMilliseconds < WatchMs)
        {
            var moving = _scroll.IsScrolling || _scroll.IsUserPanning;
            var atEnd = AtEnd();
            if (moving != wasMoving)
                Mark(moving ? "move-on" : "move-off");
            if (atEnd != wasAtEnd)
                Mark(atEnd ? "end-on" : "end-off");
            wasMoving = moving;
            wasAtEnd = atEnd;
            await Task.Delay(16);
        }
        Mark("watch-end");
        _clockOn = false;
        Log($"loadmore kind=blazor {(_diag ? ClockSummary(true) : "")} rows={_items.Count} pages={_pages}");
        Log("autorun done");
    }

    // ---- frame clock ------------------------------------------------------------------------------

    private void ClockStart()
    {
        if (!_diag)
            return;
        _gaps.Clear();
        _busy.Clear();
        _atEndMs = 0;
        _lastFrameEnd = 0;
        _binds0 = BenchRow.Binds;
        _clockOn = true;
    }

    private void FrameDrawn()
    {
        var now = Stopwatch.GetTimestamp();
        if (_clockOn && _lastFrameEnd != 0)
        {
            var gap = Ms(_lastFrameEnd, now);
            _gaps.Add(gap);
            _busy.Add(Ms(_frameStart, now));
            if (AtEnd())
                _atEndMs += gap;
        }
        _lastFrameEnd = now;
    }

    private string ClockSummary(bool feed)
    {
        var gaps = _gaps.OrderBy(g => g).ToList();
        var busy = _busy.OrderBy(g => g).ToList();
        static double At(List<double> s, double q) => s.Count == 0 ? 0 : s[Math.Min(s.Count - 1, (int)(q * s.Count))];
        var median = At(gaps, 0.5);
        var end = feed ? string.Create(CultureInfo.InvariantCulture, $" atEndMs={_atEndMs:0}") : "";
        return string.Create(CultureInfo.InvariantCulture,
            $"frames={gaps.Count} median={median:0.0} p95={At(gaps, 0.95):0.0} p99={At(gaps, 0.99):0.0} max={(gaps.Count > 0 ? gaps[^1] : 0):0.0} long={gaps.Count(g => g > median * 1.5)}{end} cpuP50={At(busy, 0.5):0.0} cpuP99={At(busy, 0.99):0.0} managedMB={GC.GetTotalMemory(false) / 1048576.0:0} rowBinds={BenchRow.Binds - _binds0} cache={_cache}");
    }

    private static double Ms(long a, long b) => (b - a) * 1000.0 / Stopwatch.Frequency;

    private static void Log(string line) => Console.WriteLine("LISTBENCH " + line);

    /// <summary>A moment the host lines up with the presented frames: wall clock in ns (the phone's offset maps it).</summary>
    private static void Mark(string name, long ns = 0, string extra = "") => Log($"mark {name} t={(ns == 0 ? NowNs() : ns)}{extra}");

    private static long NowNs() => (DateTime.UtcNow - DateTime.UnixEpoch).Ticks * 100;
}
