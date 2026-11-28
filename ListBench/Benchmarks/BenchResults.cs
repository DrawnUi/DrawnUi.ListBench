using System.Globalization;

namespace ListBench.Benchmarks;

/// <summary>One check of the full run: a list (native or DrawnUI) on one case, and where its last result is kept.</summary>
public sealed record BenchCheck(string Case, string Rows, bool Drawn)
{
    public string Id => $"{Case}-{Rows}-{(Drawn ? "drawn" : "native")}";
    public string AutoRun => Case == "loadmore" ? (Drawn ? "loadmore-drawn" : "loadmore-native") : (Drawn ? "drawn" : "native");
}

/// <summary>
/// Last result of every check, kept on the device (Preferences), so the home screen shows what ran and, once every
/// check has a result, the comparison. Each result is the numbers of its LISTBENCH line, by name.
/// </summary>
public static class BenchResults
{
    /// <summary>The full run, in the order it runs: the case, then even before uneven, native before DrawnUI.</summary>
    public static readonly IReadOnlyList<BenchCheck> All =
        (from c in new[] { "scroll", "loadmore" }
         from r in new[] { "even", "uneven" }
         from d in new[] { false, true }
         select new BenchCheck(c, r, d)).ToList();

    public static void Save(string @case, bool drawn, IDictionary<string, double> values)
    {
        var id = new BenchCheck(@case, BenchAutoRun.Uneven ? "uneven" : "even", drawn).Id;
        var text = string.Join(" ", values.Select(v => FormattableString.Invariant($"{v.Key}={v.Value}")));
        Preferences.Set("check:" + id, text);
        Preferences.Set("check:" + id + ":at", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
    }

    public static Dictionary<string, double>? Load(BenchCheck check)
    {
        var text = Preferences.Get("check:" + check.Id, null);
        return text == null ? null : Parse(text);
    }

    public static string? When(BenchCheck check) => Preferences.Get("check:" + check.Id + ":at", null);

    public static void Clear()
    {
        foreach (var check in All)
        {
            Preferences.Remove("check:" + check.Id);
            Preferences.Remove("check:" + check.Id + ":at");
        }
    }

    /// <summary>
    /// The numbers of a LISTBENCH line by name: "frames=440 median=10.9 render: frames=436" gives frames, median and
    /// render.frames (a name ending in a colon prefixes the names after it). Values with units ("62.4MB") keep the number.
    /// </summary>
    public static Dictionary<string, double> Parse(string line)
    {
        var values = new Dictionary<string, double>();
        var prefix = "";
        foreach (var token in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.EndsWith(':'))
            {
                prefix = token[..^1] + ".";
                continue;
            }
            var eq = token.IndexOf('=');
            if (eq <= 0)
                continue;
            var number = new string(token[(eq + 1)..].TakeWhile(c => char.IsDigit(c) || c is '.' or '-').ToArray());
            if (double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                values.TryAdd(prefix + token[..eq], value);
        }
        return values;
    }
}
