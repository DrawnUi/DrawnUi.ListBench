using ListBench.Benchmarks;
using ListBench.Resources.Templates;
using ListBench.ViewModels;

namespace ListBench.Pages;

/// <summary>
/// One benchmark screen: the stats of the last run on top, the 10k list below, either a MAUI CollectionView with the
/// original XAML row templates or a DrawnUI list drawing the same rows on one canvas. Same view model either way.
/// </summary>
public partial class ListPage : BenchPage
{
    private readonly BenchmarkListViewModel _vm = new();
    private readonly bool _drawn;
    private readonly bool _uneven;
    private CollectionView _native;
    private SkiaScroll _scroll;
    private SkiaStack _list;
    private int _lastWindowStart;
    private object _shownItems;
    // the items of the first canvas frame that drew rows, none of them a placeholder, after ItemsSource was applied
    private volatile object _drawnItems;
    private int _renderedAtFrameStart, _placeholdersAtFrameStart;
    private long _frameStartNs, _drawnFrameNs;
    private bool _started;

    public ListPage(bool drawn, bool uneven)
    {
        _drawn = drawn;
        _uneven = uneven;
        Title = (drawn ? "DrawnUI" : "CollectionView") + (uneven ? ", uneven rows" : ", even rows");
        BindingContext = _vm;
        BackgroundColor = Application.Current?.RequestedTheme == AppTheme.Dark ? Color.FromArgb("#141218") : Colors.White;

        var list = drawn ? CreateDrawnList() : CreateNativeList();
        Content = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children = { new StatsHeader(_vm), list },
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
        };
        _native.SetBinding(ItemsView.ItemsSourceProperty, nameof(BenchmarkListViewModel.Items));
        // rows are laid out in the traversal of the frame before the first callback that sees them
        ListBenchDriver.TrackRows(_vm, "native", () => ListProbe.NativeRowsShown(_native), () => ListProbe.PreviousVsyncNs);
        return _native;
    }

    private View CreateDrawnList()
    {
        var palette = RowPalette.Current();
        var canvas = new Canvas
        {
            RenderingMode = RenderingModeType.Accelerated,
            Gestures = GesturesMode.Enabled,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
            Content = new SkiaScroll
            {
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Fill,
                Content = new SkiaStack
                {
                    Spacing = 0,
                    RecyclingTemplate = RecyclingTemplate.Enabled,
                    ReserveTemplates = int.TryParse(BenchAutoRun.Reserve, out var reserve) ? reserve : 0, // TEMP experiment
                    // every even row has the height of the first one; uneven rows are measured as they come
                    MeasureItemsStrategy = _uneven ? MeasuringStrategy.MeasureVisible : MeasuringStrategy.MeasureFirst,
                    ItemTemplate = new DataTemplate(() => new RichRowCell(palette, _uneven)),
                }
                .ObserveProperty(_vm, nameof(BenchmarkListViewModel.Items), me => me.ItemsSource = _vm.Items)
                .WhenItemsSourceChangesApplied(me => _shownItems = me.ItemsSource)
                .Assign(out _list)
            }.Assign(out _scroll)
        };
        canvas.WillDraw += (_, _) =>
        {
            ListProbe.RenderFrameStarted();
            if (!ListProbe.CountRows)
                return;
            _frameStartNs = ListProbe.NowNs();
            _renderedAtFrameStart = RichRowCell.Rendered;
            _placeholdersAtFrameStart = RichRowCell.Placeholders;
        };
        if (ListProbe.Diag)
        ListProbe.FrameEvents = () =>
        {
            var start = _list.ItemsWindow?.WindowStart ?? 0;
            var slid = start != _lastWindowStart;
            _lastWindowStart = start;
            return RichRowCell.TakeFrameEvents() + (slid ? "slide " : "") + (Interlocked.Exchange(ref RichRowCell.PlaceholdersInFrame, 0) is var p and > 0 ? $"placeholders={p}" : "");
        };
        canvas.WasDrawn += (_, _) =>
        {
            ListProbe.RenderFrameEnded();
            if (!ListProbe.CountRows)
                return;
            var shown = _shownItems;
            if (shown != null && !ReferenceEquals(_drawnItems, shown)
                && RichRowCell.Rendered > _renderedAtFrameStart && RichRowCell.Placeholders == _placeholdersAtFrameStart)
            {
                _drawnFrameNs = _frameStartNs;
                _drawnItems = shown;
            }
        };
        // stops on the frame after the one that drew the new rows, as the CollectionView, Rust and Flutter checks do
        ListBenchDriver.TrackRows(_vm, "drawnui", () => _vm.Items.Count > 0 && ReferenceEquals(_drawnItems, _vm.Items), () => _drawnFrameNs);
        return canvas;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (_started)
            return;
        _started = true;
        ListProbe.CountRows = true;

        // arrive with data: the first (cold) run starts with the page
        _vm.LoadItemsCommand.Execute(null);

        if (BenchAutoRun.Mode != null)
        {
            var kind = _drawn ? "drawnui" : "native";
            Dispatcher.Dispatch(() => ListBenchDriver.AutoRunAsync(_vm, kind, () => _drawn
                ? y => _scroll.ViewportOffsetY = -(float)y
                : ListProbe.NativeScroller(_native),
                _drawn ? () => RichRowCell.Breakdown() + " " + RichRowCell.CacheMemory() + " " + SurfacePoolMB(_scroll?.Superview) + " " + RichRowCell.Allocations() : null,
                _drawn ? () => (Interlocked.Exchange(ref RichRowCell.Placeholders, 0), Interlocked.Exchange(ref RichRowCell.Rendered, 0)) : null,
                _drawn ? () =>
                {
                    // by steps, as RecyclerView.ScrollBy for CollectionView: ScrollBy counts as scrolling, as a
                    // finger does, and moves from where the content is (the built-in window shifts the offset)
                    double last = 0;
                    var logged = false;
                    new RangeAnimator(_scroll).Start(y =>
                        {
                            _scroll.ScrollBy(0, (float)(y - last));
                            last = y;
                            if (!logged && y > ListProbe.ScrollDistance / 2)
                            {
                                logged = true;
                                ListProbe.Log($"scroll mid isScrolling={_scroll.IsScrolling}");
                            }
                        },
                        0, ListProbe.ScrollDistance, (uint)(ListProbe.ScrollSeconds * 1000), Easing.Linear);
                } : null));
        }
    }
}

public partial class ListPage
{
    // TEMP: bytes parked in the canvas surface pool (protected DrawnView.SurfaceCacheManager)
    static string SurfacePoolMB(object canvas)
    {
        var mgr = canvas?.GetType().GetProperty("SurfaceCacheManager", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.GetValue(canvas);
        var bytes = mgr?.GetType().GetProperty("PooledBytes")?.GetValue(mgr) as long?;
        return FormattableString.Invariant($"surfacePoolMB={(bytes ?? -1) / 1048576.0:0}");
    }
}

/// <summary>Result of the last run and the run button, in the place of the original page's stats card.</summary>
public class StatsHeader : Border
{
    public StatsHeader(BenchmarkListViewModel vm)
    {
        var dark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var text = dark ? Colors.White : Color.FromArgb("#212121");
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 };
        Stroke = Colors.Transparent;
        BackgroundColor = dark ? Color.FromArgb("#2B2930") : Color.FromArgb("#F3EDF7");
        Margin = new Thickness(16, 8);
        Padding = new Thickness(16, 12);
        // one height in every run and in the Flutter / Rust twins: the list gets the same room whatever the numbers say
        HeightRequest = 166;

        Label Line(string path, double size, bool bold = false)
        {
            var label = new Label { FontSize = size, TextColor = text, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, MaxLines = 1 };
            label.SetBinding(Label.TextProperty, path);
            return label;
        }

        var phases = new Label { FontSize = 12, TextColor = text, Opacity = 0.8, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
        phases.SetBinding(Label.TextProperty, new MultiBinding
        {
            StringFormat = "JSON {0} · LINQ {1} · Dates {2} · Bind {3}",
            Bindings =
            {
                new Binding(nameof(BenchmarkListViewModel.Phase1Text)), new Binding(nameof(BenchmarkListViewModel.Phase2Text)),
                new Binding(nameof(BenchmarkListViewModel.Phase3Text)), new Binding(nameof(BenchmarkListViewModel.Phase4Text)),
            }
        });

        var run = new Button { Text = "Run benchmark", CornerRadius = 20, Margin = new Thickness(0, 8, 0, 0) };
        run.SetBinding(Button.CommandProperty, nameof(BenchmarkListViewModel.LoadItemsCommand));
        run.SetBinding(IsEnabledProperty, nameof(BenchmarkListViewModel.CanRun));

        Content = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                new HorizontalStackLayout { Spacing = 8, Children = { Line(nameof(BenchmarkListViewModel.TotalMsText), 28, true), Line(nameof(BenchmarkListViewModel.RunLabel), 12) } },
                Line(nameof(BenchmarkListViewModel.ThroughputText), 12),
                phases,
                run,
            }
        };
    }
}
