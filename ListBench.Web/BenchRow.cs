using ListBench.Models;

namespace ListBench.Web;

/// <summary>
/// RichRowCell of the MAUI app, as the Rust twin draws it: avatar with initials, name, email, optional bio, two tag
/// pills, score pill, department, status dot. Same sizes and paddings; the whole row is one cached picture.
/// </summary>
public sealed class BenchRow : SkiaDynamicDrawnCell
{
    /// <summary>Rows bound so far, and rows drawn as a placeholder / drawn at all.</summary>
    public static int Binds, Placeholders, Drawn;

    private SkiaShape _avatar = default!, _scorePill = default!, _dot = default!;
    private SkiaLabel _initials = default!, _title = default!, _email = default!, _bio = default!, _tag1 = default!, _tag2 = default!, _score = default!, _dept = default!, _status = default!;

    public BenchRow(bool withBio, SkiaCacheType cache)
    {
        HorizontalOptions = LayoutOptions.Fill;
        Padding = new Thickness(16, 4);
        UseCache = cache;
        Children = new List<SkiaControl>
        {
            new SkiaShape
            {
                CornerRadius = 14, BackgroundColor = Theme.Surface, HorizontalOptions = LayoutOptions.Fill, Padding = new Thickness(12, 10),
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
                                Children = new List<SkiaControl> { Text(15, "RobotoBold").Center().Assign(out _initials) }
                            }.Assign(out _avatar).SetGrid(0, 0),
                            new SkiaStack
                            {
                                Spacing = 3, VerticalOptions = LayoutOptions.Center,
                                Children = new List<SkiaControl>
                                {
                                    Text(15, "RobotoBold", maxLines: 1).Assign(out _title),
                                    Text(11, opacity: 0.7, maxLines: 1).Assign(out _email),
                                    Text(12, opacity: 0.85).FillX().WithVisibility(withBio).Assign(out _bio),
                                    new SkiaRow { Spacing = 4, Children = new List<SkiaControl> { TagPill(out _tag1), TagPill(out _tag2) } },
                                }
                            }.SetGrid(1, 0),
                            new SkiaStack
                            {
                                Spacing = 4, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.End,
                                Children = new List<SkiaControl>
                                {
                                    new SkiaShape
                                    {
                                        CornerRadius = 10, Padding = new Thickness(9, 3), HorizontalOptions = LayoutOptions.End,
                                        Children = new List<SkiaControl> { Text(12, "RobotoBold").Assign(out _score) }
                                    }.Assign(out _scorePill),
                                    Text(10, opacity: 0.75).EndX().Assign(out _dept),
                                    new SkiaRow
                                    {
                                        Spacing = 5, HorizontalOptions = LayoutOptions.End,
                                        Children = new List<SkiaControl>
                                        {
                                            new SkiaShape { Type = ShapeType.Circle, WidthRequest = 8, HeightRequest = 8, VerticalOptions = LayoutOptions.Center }.Assign(out _dot),
                                            Text(10).CenterY().Assign(out _status),
                                        }
                                    },
                                }
                            }.SetGrid(2, 0),
                        }
                    }.WithColumnDefinitions("Auto,*,Auto").WithRowDefinitions("Auto"),
                }
            },
        };
    }

    private static SkiaLabel Text(double size, string font = null, double opacity = 1, int maxLines = -1) => new()
    {
        FontSize = size,
        FontFamily = font ?? "Roboto",
        TextColor = Colors.White,
        Opacity = opacity,
        MaxLines = maxLines,
        CharacterSpacing = Theme.BodyMediumSpacing,
    };

    private static SkiaShape TagPill(out SkiaLabel label) => new()
    {
        CornerRadius = 9, Padding = new Thickness(7, 2), BackgroundColor = Theme.Pill,
        Children = new List<SkiaControl> { Text(10).WithTextColor(Theme.OnPill).Assign(out label) }
    };

    public override void DrawPlaceholder(DrawingContext context) { Placeholders++; base.DrawPlaceholder(context); }

    public override void Render(DrawingContext context) { Drawn++; base.Render(context); }

    protected override void SetContent(object ctx)
    {
        base.SetContent(ctx);
        if (ctx is not BenchmarkItem item) return;
        Binds++;
        _avatar.BackgroundColor = item.AvatarColor; _initials.Text = item.Initials; _title.Text = item.Title; _email.Text = item.Email;
        if (_bio.IsVisible) _bio.Text = item.Bio;
        _tag1.Text = item.Tag1; _tag2.Text = item.Tag2; _scorePill.BackgroundColor = item.ScoreColor; _score.Text = item.ScoreText;
        _dept.Text = item.Department; _dot.BackgroundColor = item.StatusColor; _status.Text = item.StatusLabel;
    }
}

/// <summary>The bench's dark theme and BenchFlutter's Material 3 dark colors (seed #6750A4), as the Rust twin.</summary>
public static class Theme
{
    public static readonly Color Page = Color.Parse("#141218");
    public static readonly Color Header = Color.Parse("#2B2930");
    public static readonly Color HeaderHover = Color.Parse("#36343B");
    public static readonly Color Surface = Color.Parse("#36343B");
    public static readonly Color Pill = Color.Parse("#4A4458");
    public static readonly Color OnPill = Color.Parse("#E8DEF8");
    public static readonly Color OnSurface = Color.Parse("#E6E0E9");
    public static readonly Color OnSurfaceVariant = Color.Parse("#CAC4D0");
    public static readonly Color Primary = Color.Parse("#D0BCFF");
    public static readonly Color PrimaryHover = Color.Parse("#DCCDFF");
    public static readonly Color OnPrimary = Color.Parse("#381E72");
    public static readonly Color PrimaryContainer = Color.Parse("#4D3D75");
    public static readonly Color DisabledFill = Color.Parse("#1FE6E0E9"); // on-surface at 12 %
    public static readonly Color DisabledText = Color.Parse("#61E6E0E9"); // on-surface at 38 %

    /// <summary>Material 3 text lines (bodyMedium 1.43, bodyLarge 1.5 x the font size) against a label's own 1.172 x.</summary>
    public const double BodyMediumLine = 1.43 / 1.172;
    public const double BodyLargeLine = 1.5 / 1.172;
    /// <summary>Material 3 letter spacing in points (bodyMedium 0.25, bodyLarge 0.5, labelLarge 0.1) as character spacing 1 + it.</summary>
    public const double BodyMediumSpacing = 1.25;
    public const double BodyLargeSpacing = 1.5;
    public const double LabelLargeSpacing = 1.1;
}
