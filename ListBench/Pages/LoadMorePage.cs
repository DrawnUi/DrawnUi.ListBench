using System.Collections.ObjectModel;
using System.Diagnostics;
using ListBench.Benchmarks;
using ListBench.Models;
using ListBench.Resources.Templates;
using ListBench.ViewModels;

namespace ListBench.Pages;

/// <summary>
/// An endless feed: the list starts with one page of rows and asks for the next page 20 rows before its
/// end; each page arrives after a simulated network wait. Same rows, page size, wait and threshold for the MAUI
/// CollectionView (RemainingItemsThreshold) and the DrawnUI list (LoadMoreCommand + LoadMoreOffset).
/// </summary>
public class LoadMorePage : BenchPage
{
    public const int PageSize = 50;

    /// <summary>Both lists ask for the next page this many rows before their end (CollectionView counts rows, DrawnUI points).</summary>
    public const int RowsAhead = 20;
    public static readonly TimeSpan NetworkWait = TimeSpan.FromMilliseconds(800);

    /// <summary>How long the hands-free run watches the flings the host sends.</summary>
    public const double WatchSeconds = 12;

    private readonly BenchmarkListViewModel _source = new();
    private readonly ObservableCollection<BenchmarkItem> _shown = new();
    private readonly bool _drawn;
    private readonly bool _uneven;
    private List<BenchmarkItem> _all = new();
    private CollectionView _native;
    private SkiaScroll _scroll;
    private bool _loading, _started;
    private long _watchStart;
    private int _pages;
    private readonly Label _status;

    public LoadMorePage(bool drawn, bool uneven)
    {
        _drawn = drawn;
        _uneven = uneven;
        Title = (drawn ? "DrawnUI" : "CollectionView") + ", load more" + (uneven ? ", uneven" : "");
        var dark = Application.Current?.RequestedTheme == AppTheme.Dark;
        BackgroundColor = dark ? Color.FromArgb("#141218") : Colors.White;

        _status = new Label { FontSize = 13, Margin = new Thickness(16, 8), HeightRequest = 20, MaxLines = 1, VerticalTextAlignment = TextAlignment.Center,TextColor = dark ? Colors.White : Color.FromArgb("#212121"), Text = "loading data…" };
        var list = drawn ? CreateDrawnList() : CreateNativeList();
        Content = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children = { _status, list },
        };
        Grid.SetRow(list, 1);
    }

    private View CreateNativeList()
    {
        var templates = new RowTemplates();
        Resources.MergedDictionaries.Add(templates);
        _native = new CollectionView
        {
            ItemsLayout = LinearItemsLayout.Vertical,
            ItemTemplate = (DataTemplate)templates[_uneven ? "UnevenRowTemplate" : "RichRowTemplate"],
            ItemsSource = _shown,
            RemainingItemsThreshold = RowsAhead,
        };
        _native.RemainingItemsThresholdReached += (_, _) => LoadMore();

        return _native;
    }

    private View CreateDrawnList()
    {
        var palette = RowPalette.Current();
        return new Canvas
        {
            RenderingMode = RenderingModeType.Accelerated,
            Gestures = GesturesMode.Enabled,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
            Content = new SkiaScroll
            {
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Fill,
                LoadMoreCommand = new Command(() => MainThread.BeginInvokeOnMainThread(LoadMore)), // the scroll asks from its render thread
                Content = new SkiaStack
                {
                    Spacing = 0,
                    RecyclingTemplate = RecyclingTemplate.Enabled,
                    MeasureItemsStrategy = _uneven ? MeasuringStrategy.MeasureVisible : MeasuringStrategy.MeasureFirst,
                    ItemTemplate = new DataTemplate(() => new RichRowCell(palette, _uneven)),
                    ItemsSource = _shown,
                }
            }
            .Adapt(me => me.LoadMoreOffset = (float)(2 * DeviceDisplay.MainDisplayInfo.Height / DeviceDisplay.MainDisplayInfo.Density)) // until rows are measured
            .Assign(out _scroll)
        };
    }

    /// <summary>DrawnUI's distance in points for <see cref="RowsAhead"/> rows, from the rows measured so far.</summary>
    private async void SetDistanceFromRows()
    {
        while (_scroll.ContentSize.Units.Height <= 0)
            await Task.Delay(50);
        _scroll.LoadMoreOffset = (float)(RowsAhead * _scroll.ContentSize.Units.Height / _shown.Count);
        ListProbe.Log(FormattableString.Invariant($"loadmore distance={_scroll.LoadMoreOffset:0}pt"));
    }

    private async void LoadMore()
    {
        ListProbe.Log(FormattableString.Invariant($"loadmore asked at={ListProbe.Ms(_watchStart, Stopwatch.GetTimestamp()):0} rows={_shown.Count} busy={_loading}"));
        if (_loading || _all.Count == 0 || _shown.Count >= _all.Count)
            return;
        _loading = true;
        await Task.Delay(NetworkWait);
        var from = _shown.Count;
        foreach (var item in _all.Skip(from).Take(PageSize))
            _shown.Add(item);
        _pages++;
        _status.Text = $"{_shown.Count} rows, {_pages} pages loaded";
        _loading = false;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_started)
            return;
        _started = true;

        // the data of the list benchmark, built once; the feed then hands it out page by page
        _source.LoadItemsCommand.Execute(null);
        while (!_source.CanRun || _source.Items.Count == 0)
            await Task.Delay(100);
        _all = _source.Items.ToList();
        foreach (var item in _all.Take(PageSize))
            _shown.Add(item);
        if (_drawn)
            SetDistanceFromRows();
        _status.Text = $"{_shown.Count} rows, first page";

        if (BenchAutoRun.Mode is "loadmore-native" or "loadmore-drawn")
            Dispatcher.Dispatch(AutoScrollAsync);
    }

    /// <summary>
    /// Watches 12 s of flings sent by the host (adb input swipe, the same for both lists: real touch, so each list
    /// handles it as a finger) and reports frames, rows reached and the time the list sat at its end waiting for a page.
    /// </summary>
    private async void AutoScrollAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(3));
        var kind = _drawn ? "drawnui" : "native";
        var atEnd = _drawn ? (Func<bool>)DrawnAtEnd : NativeAtEnd();
        var moving = _drawn ? (Func<bool>)(() => _scroll.IsScrolling || _scroll.IsUserPanning) : NativeMoving();
        if (ListProbe.Diag)
        {
            ListProbe.RenderClockReset();
            ListProbe.RenderClockOn = true;
        }
        // the host starts its flings on this line
        ListProbe.Log($"scroll ready kind={kind}");
        // Android: real flings, from the host (dev/run-all.sh) or from the in-app runner. iOS lets no app send itself
        // touches, so there both lists are scrolled from code at one speed instead
        if (!OperatingSystem.IsAndroid() || BenchAutoRun.DriveFromCode)
            ScrollFromCode();
        else if (BenchRunner.Running)
            _ = BenchRunner.FlingAsync();

        var gaps = new List<double>(2048);
        double endMs = 0;
        long start = Stopwatch.GetTimestamp(), last = start;
        _watchStart = start;
        var done = new TaskCompletionSource();
        bool wasMoving = false, wasAtEnd = false;
        ListProbe.Mark("watch-start", ListProbe.ToNs(start));
        ListProbe.EachFrame(() =>
        {
            var now = Stopwatch.GetTimestamp();
            var dt = ListProbe.Ms(last, now);
            last = now;
            gaps.Add(dt);
            // at its end (scrolled as far as it goes) while the next page is on its way, as in every twin app
            var end = _loading && atEnd();
            if (end)
                endMs += dt;
            // the host scores frame gaps only while the list moves, and adds up the time it sits at its end
            var move = moving();
            if (move != wasMoving)
                ListProbe.Mark(move ? "move-on" : "move-off", ListProbe.VsyncNs);
            if (end != wasAtEnd)
                ListProbe.Mark(end ? "end-on" : "end-off", ListProbe.VsyncNs);
            wasMoving = move;
            wasAtEnd = end;
            if (ListProbe.Ms(start, now) < WatchSeconds * 1000)
                return true;
            ListProbe.Mark("watch-end", ListProbe.ToNs(now));
            done.TrySetResult();
            return false;
        });
        await done.Task;
        ListProbe.RenderClockOn = false;

        gaps.RemoveAt(0);
        gaps.Sort();
        var median = gaps[gaps.Count / 2];
        var line = FormattableString.Invariant(
            $"loadmore kind={kind} frames={gaps.Count} median={median:0.0} p99={gaps[(int)(gaps.Count * 0.99)]:0.0} long={gaps.Count(g => g > median * 1.5)} rows={_shown.Count} pages={_pages} atEndMs={endMs:0}{ListProbe.RenderClockSummary()} {ListProbe.Memory()}");
        ListProbe.Log(line);
        ListBenchDriver.SaveResult("loadmore", _drawn, line);
        Console.WriteLine("LISTBENCH autorun done");
        BenchRunner.CheckDone();
    }

    /// <summary>Speed of the code-driven scroll on iOS: faster than one page per network wait, as a fling.</summary>
    public const double CodeScrollSpeed = 4000; // points per second

    private void ScrollFromCode()
    {
        Func<double, bool> step = _drawn ? DrawnStep : NativeStep();
        long start = Stopwatch.GetTimestamp(), last = start;
        ListProbe.EachFrame(() =>
        {
            var now = Stopwatch.GetTimestamp();
            step(CodeScrollSpeed * ListProbe.Ms(last, now) / 1000);
            last = now;
            return ListProbe.Ms(start, now) < WatchSeconds * 1000;
        });
    }

    /// <summary>Moves the DrawnUI list down by up to <c>points</c>, stopping at its end.</summary>
    private bool DrawnStep(double points)
    {
        _scroll.ScrollBy(0, (float)points); // kept inside the content
        return true;
    }

    /// <summary>Moves the native list down by up to <c>points</c>, stopping at its end.</summary>
    private Func<double, bool> NativeStep()
    {
#if IOS || MACCATALYST
        var list = ListProbe.FindCollectionView(_native)!;
        return points =>
        {
            var max = Math.Max(0, list.ContentSize.Height - list.Bounds.Height + list.AdjustedContentInset.Bottom);
            var y = Math.Min(max, list.ContentOffset.Y + points);
            list.SetContentOffset(new CoreGraphics.CGPoint(list.ContentOffset.X, y), false);
            return true;
        };
#else
        return _ => false;
#endif
    }

    private Func<bool> NativeAtEnd()
    {
#if ANDROID
        var list = (AndroidX.RecyclerView.Widget.RecyclerView)_native.Handler!.PlatformView!;
        return () => !list.CanScrollVertically(1);
#elif IOS || MACCATALYST
        var list = ListProbe.FindCollectionView(_native)!;
        return () => list.ContentOffset.Y >= list.ContentSize.Height - list.Bounds.Height + list.AdjustedContentInset.Bottom - 1;
#else
        return () => false;
#endif
    }

    /// <summary>The native list is dragged or settling (RecyclerView scroll state), not at rest.</summary>
    private Func<bool> NativeMoving()
    {
#if ANDROID
        var list = (AndroidX.RecyclerView.Widget.RecyclerView)_native.Handler!.PlatformView!;
        return () => list.ScrollState != AndroidX.RecyclerView.Widget.RecyclerView.ScrollStateIdle;
#elif IOS || MACCATALYST
        var list = ListProbe.FindCollectionView(_native)!;
        return () => list.Dragging || list.Decelerating;
#else
        return () => false;
#endif
    }

    private bool DrawnAtEnd() =>
        _scroll.ViewportOffsetY <= -Math.Max(0, _scroll.ContentSize.Units.Height - _scroll.Viewport.Units.Height) + 1;
}
