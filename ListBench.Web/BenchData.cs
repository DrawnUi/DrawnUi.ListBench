using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ListBench.Models;

namespace ListBench.Web;

/// <summary>
/// The data and the three timed phases of BenchmarkListViewModel in the MAUI app (from the HorusStudio Material Design
/// Controls sample benchmark by Seba Cabrera): same seeded JSON, same mapping and sorting, same date pass. The browser
/// has one thread, so the phases run on it, as in the Rust twin's browser build.
/// </summary>
public static class BenchData
{
    public const int ItemCount = 10_000;
    private const int DataSeed = 42;

    private static readonly string[] FirstNames =
    {
        "James", "Olivia", "Ethan", "Emma", "Liam", "Ava", "Noah", "Sophia",
        "Mason", "Isabella", "Lucas", "Mia", "Henry", "Charlotte", "Owen", "Amelia",
        "Jack", "Harper", "Leo", "Evelyn", "Nathan", "Grace", "Oliver", "Chloe",
    };

    private static readonly string[] LastNames =
    {
        "Bennett", "Carter", "Mitchell", "Harrison", "Brooks", "Sullivan", "Parker", "Hayes",
        "Coleman", "Foster", "Reeves", "Wallace", "Hudson", "Barrett", "Fletcher", "Grayson",
        "Whitaker", "Sinclair", "Prescott", "Ashford", "Donovan", "Kingsley", "Marshall", "Rowland",
    };

    private static readonly string[] Domains = { "acme.io", "northwind.co", "globex.com", "initech.dev" };

    private static readonly string[] DepartmentPool =
    {
        "Engineering", "Engineering", "Engineering", "Engineering",
        "Sales", "Sales", "Sales",
        "Marketing", "Marketing",
        "Design", "Design",
        "Finance", "HR",
    };

    private static readonly string[][] TagPool =
    {
        new[] { "senior", "backend" },
        new[] { "remote", "fulltime" },
        new[] { "junior", "frontend" },
        new[] { "lead", "mobile" },
        new[] { "contract", "data" },
        new[] { "intern", "devops" },
    };

    private static readonly Color ScoreHigh = Color.Parse("#2E7D32");
    private static readonly Color ScoreMid = Color.Parse("#EF6C00");
    private static readonly Color ScoreLow = Color.Parse("#B3261E");
    private static readonly Color ActiveColor = Color.Parse("#2E7D32");
    private static readonly Color InactiveColor = Color.Parse("#79747E");

    private static readonly Color[] AvatarPalette =
    {
        Color.Parse("#5E35B1"), Color.Parse("#00897B"), Color.Parse("#C2185B"),
        Color.Parse("#1E88E5"), Color.Parse("#F4511E"), Color.Parse("#43A047"),
        Color.Parse("#6D4C41"), Color.Parse("#3949AB"),
    };

    private static string _json = string.Empty;

    public record Result(long Json, long Linq, long Dates, List<BenchmarkItem> Items);

    /// <summary>Phases 1-3: JSON deserialize, LINQ map + sort, date parse and format. The JSON is built once, untimed.</summary>
    public static Result Run()
    {
        if (string.IsNullOrEmpty(_json))
            _json = BuildJson(ItemCount);

        var sw = Stopwatch.StartNew();
        var dtos = JsonSerializer.Deserialize(_json, SampleJsonContext.Default.ListBenchmarkRawDto)!;
        var json = sw.ElapsedMilliseconds;

        sw.Restart();
        var list = dtos
            .Select((dto, i) => MapItem(dto, i + 1))
            .OrderByDescending(x => x.Score)
            .ToList();
        var linq = sw.ElapsedMilliseconds;

        sw.Restart();
        foreach (var item in list)
        {
            if (DateTime.TryParseExact(item.FormattedDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                item.FormattedDate = dt.ToString("MMM dd, yyyy", CultureInfo.InvariantCulture);
        }
        var dates = sw.ElapsedMilliseconds;

        return new Result(json, linq, dates, list);
    }

    private static BenchmarkItem MapItem(BenchmarkRawDto dto, int index)
    {
        var score = dto.Score;
        var parts = dto.Name.Split(' ');
        var initials = parts.Length >= 2
            ? $"{parts[0][0]}{parts[1][0]}"
            : dto.Name.Length > 0 ? dto.Name[..1] : "?";

        return new BenchmarkItem
        {
            Index = index,
            Title = dto.Name,
            Email = dto.Email,
            Department = dto.Department,
            Score = score,
            ScoreText = score.ToString(),
            FormattedDate = dto.RegisteredAt,
            TagsDisplay = string.Join(" · ", dto.Tags),
            Tag1 = dto.Tags.Length > 0 ? dto.Tags[0] : string.Empty,
            Tag2 = dto.Tags.Length > 1 ? dto.Tags[1] : string.Empty,
            IsActive = dto.IsActive,
            ScoreColor = score >= 75 ? ScoreHigh : score >= 40 ? ScoreMid : ScoreLow,
            StatusColor = dto.IsActive ? ActiveColor : InactiveColor,
            StatusLabel = dto.IsActive ? "Active" : "Inactive",
            Initials = initials.ToUpperInvariant(),
            AvatarColor = AvatarPalette[(uint)dto.Id % AvatarPalette.Length],
        };
    }

    private static string BuildJson(int count)
    {
        var rng = new Random(DataSeed);
        var sb = new StringBuilder(count * 190);
        sb.Append('[');
        var baseDate = new DateTime(2020, 1, 1);

        for (var i = 0; i < count; i++)
        {
            var first = FirstNames[rng.Next(FirstNames.Length)];
            var last = LastNames[rng.Next(LastNames.Length)];
            var dept = DepartmentPool[rng.Next(DepartmentPool.Length)];
            var tags = TagPool[rng.Next(TagPool.Length)];
            var score = (int)Math.Clamp((rng.NextDouble() + rng.NextDouble() + rng.NextDouble()) / 3 * 100, 0, 100);
            var date = baseDate.AddDays(rng.Next(0, 2190)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var active = rng.NextDouble() > 0.22 ? "true" : "false";
            var domain = Domains[rng.Next(Domains.Length)];
            var email = $"{first}.{last}{i % 97}@{domain}".ToLowerInvariant();

            sb.Append($"{{\"id\":{i},\"name\":\"{first} {last}\",\"email\":\"{email}\",\"department\":\"{dept}\",\"score\":{score},\"registered_at\":\"{date}\",\"tags\":[\"{tags[0]}\",\"{tags[1]}\"],\"is_active\":{active}}}");
            if (i < count - 1) sb.Append(',');
        }

        sb.Append(']');
        return sb.ToString();
    }
}
