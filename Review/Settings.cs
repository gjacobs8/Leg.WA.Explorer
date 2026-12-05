using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace WALeg.Review;

public sealed record Settings(string[] Whitelist, string[] Blacklist, string Prompt, string Model)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static Settings Parse(string input)
    {
        var s = JsonSerializer.Deserialize<Settings>(input, Json)
                ?? throw new ArgumentException("Settings must be a JSON object.");
        if (s.Whitelist is null || s.Blacklist is null || string.IsNullOrWhiteSpace(s.Prompt) ||
            string.IsNullOrWhiteSpace(s.Model))
            throw new ArgumentException("Settings require whitelist, blacklist, prompt and model.");
        if (s.Whitelist.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Remove blank whitelist entries.");
        foreach (var id in s.Blacklist) BillNumber(id);
        return s with { Whitelist = s.Whitelist.Select(t => Regex.Replace(t.Trim(), @"\s+", " "))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray() };
    }

    public static string BillNumber(string? value)
    {
        var m = Regex.Match(value?.Trim() ?? "", @"^(?:[A-Z0-9]*[A-Z]\s*)?(\d{4})$", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : throw new ArgumentException($"Invalid bill number '{value}'. Example: HB 1386 or 1386.");
    }

    public static string Biennium(int year)
    {
        int start = year % 2 == 0 ? year - 1 : year;
        return $"{start}-{(start + 1) % 100:00}";
    }

    // Include the next session during December prefiling in even-numbered years.
    public static string[] Biennia(DateOnly today)
    {
        int year = today.Year;
        if (year % 2 == 0 && today.Month == 12) year++;
        int latestStart = year % 2 == 0 ? year - 1 : year;
        return Enumerable.Range(0, (latestStart - 1991) / 2 + 1)
            .Select(offset => Biennium(latestStart - 2 * offset)).ToArray();
    }

    public static DateTime PacificNow => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "America/Los_Angeles").DateTime;
}

public sealed class TermMatcher(IEnumerable<string> terms)
{
    private readonly (string Term, Regex Pattern)[] patterns = terms.Select(t =>
        (t, new Regex(@"(?<![\p{L}\p{N}])" + string.Join(@"\s+", t.Split(' ').Select(Regex.Escape)) +
            @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))).ToArray();

    public List<Hit> Find(string text)
    {
        var hits = new List<Hit>();
        foreach (var (term, pattern) in patterns)
        {
            var match = pattern.Match(text);
            if (!match.Success) continue;
            int start = Math.Max(0, match.Index - 65), end = Math.Min(text.Length, match.Index + match.Length + 80);
            hits.Add(new(term, text[start..end]));
        }
        return hits;
    }
}
public sealed record Hit(string Term, string Excerpt);
