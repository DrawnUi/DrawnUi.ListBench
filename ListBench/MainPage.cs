using ListBench.Benchmarks;
using ListBench.Pages;

namespace ListBench;

/// <summary>Home: the list benchmarks, MAUI CollectionView against DrawnUI, rows of one height or uneven.</summary>
public class MainPage : ContentPage
{
    private bool _autoRunTaken;

    public MainPage()
    {
        Title = "List Bench";
        var dark = Application.Current?.RequestedTheme == AppTheme.Dark;
        BackgroundColor = dark ? Color.FromArgb("#141218") : Colors.White;
        var text = dark ? Colors.White : Color.FromArgb("#212121");

        View Entry(string title, string detail, bool drawn, bool uneven, bool loadMore = false)
        {
            var card = new Border
            {
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
                Stroke = Colors.Transparent,
                BackgroundColor = dark ? Color.FromArgb("#2B2930") : Color.FromArgb("#F3EDF7"),
                Padding = new Thickness(16, 14),
                Content = new VerticalStackLayout
                {
                    Spacing = 2,
                    Children =
                    {
                        new Label { Text = title, FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = text },
                        new Label { Text = detail, FontSize = 13, TextColor = text, Opacity = 0.75 },
                    }
                }
            };
            SemanticProperties.SetDescription(card, title);
            card.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => { if (loadMore) Navigation.PushAsync(new LoadMorePage(drawn, uneven)); else Open(drawn, uneven); }) });
            return card;
        }

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16),
                Spacing = 12,
                Children =
                {
                    new Label { Text = "10,000 rows, same data, same look", FontSize = 15, TextColor = text, Opacity = 0.8 },
                    Entry("CollectionView, even rows", "MAUI, XAML row template", false, false),
                    Entry("DrawnUI, even rows", "SkiaStack, MeasureFirst, recycled cells", true, false),
                    Entry("CollectionView, uneven rows", "MAUI, rows with a bio of 1 to 4 lines", false, true),
                    Entry("DrawnUI, uneven rows", "SkiaStack, MeasureVisible, recycled cells", true, true),
                    new Label { Text = "Endless feed: 50 rows per page, 0.8 s network wait, next page asked 2 screens ahead", FontSize = 15, TextColor = text, Opacity = 0.8, Margin = new Thickness(0, 12, 0, 0) },
                    Entry("CollectionView, load more", "MAUI, RemainingItemsThreshold", false, false, true),
                    Entry("DrawnUI, load more", "SkiaStack, LoadMoreCommand, recycled cells", true, false, true),
                    Entry("CollectionView, load more, uneven rows", "MAUI, rows with a bio of 1 to 4 lines", false, true, true),
                    Entry("DrawnUI, load more, uneven rows", "SkiaStack, MeasureVisible, LoadMoreCommand", true, true, true),
                    new Label
                    {
                        Text = "Data, rows and the four timed phases come from the list benchmark of the HorusStudio Material Design Controls sample by Seba Cabrera.",
                        FontSize = 12, TextColor = text, Opacity = 0.6, Margin = new Thickness(0, 12, 0, 0),
                    },
                }
            }
        };
    }

    private void Open(bool drawn, bool uneven) => Navigation.PushAsync(new ListPage(drawn, uneven));

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (_autoRunTaken || BenchAutoRun.Mode is not ("native" or "drawn" or "loadmore-native" or "loadmore-drawn"))
            return;
        _autoRunTaken = true;
        Dispatcher.Dispatch(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(3)); // let the home screen settle, as a person would
            if (BenchAutoRun.Mode is "loadmore-native" or "loadmore-drawn")
                await Navigation.PushAsync(new LoadMorePage(BenchAutoRun.Mode == "loadmore-drawn", BenchAutoRun.Uneven));
            else
                Open(BenchAutoRun.Mode == "drawn", BenchAutoRun.Uneven);
        });
    }
}
