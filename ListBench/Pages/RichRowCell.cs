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

    public RichRowCell(RowPalette palette, bool withBio = false)
    {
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

    public override void Render(DrawingContext context)
    {
        Interlocked.Increment(ref Rendered);
        base.Render(context);
    }

    public override void DrawPlaceholder(DrawingContext context)
    {
        Interlocked.Increment(ref Placeholders);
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
        base.SetContent(ctx);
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
