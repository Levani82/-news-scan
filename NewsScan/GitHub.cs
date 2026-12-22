using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NewsScan;

/// <summary>
/// GitHub, two ways. (1) The Trending page of today: an ordinary web page, read with patterns, because GitHub
/// offers no data door for it. (2) Repositories created inside the window, through GitHub's search door.
/// </summary>
public static class GitHub
{
    public const string TrendingAddress = "https://github.com/trending?since=daily";

    private static readonly Regex Repo = new(@"href=""/([^/""\s]+)/([^/""\s]+)/stargazers""[^>]*>(?<inner>.*?)</a>", RegexOptions.Singleline);
    private static readonly Regex Desc = new(@"<p class=""col-9[^""]*"">(?<d>.*?)</p>", RegexOptions.Singleline);
    private static readonly Regex Today = new(@"([\d,]+)\s+stars?\s+today", RegexOptions.Singleline);
    private static readonly Regex Tags = new(@"<[^>]+>", RegexOptions.Singleline);

    private static string Clean(string html) => Regex.Replace(WebUtility.HtmlDecode(Tags.Replace(html, " ")), @"\s+", " ").Trim();
    private static int Num(string s) => int.TryParse(Regex.Replace(s, @"[^\d]", ""), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    /// <summary>Reads the repositories of a Trending page. Returns an empty list if the page's shape has changed.</summary>
    public static List<Item> ParseTrending(string html, Subject subject)
    {
        var items = new List<Item>();
        var parts = html.Split("<article class=\"Box-row\"");
        foreach (var part in parts.Skip(1))
        {
            var r = Repo.Match(part);
            if (!r.Success) continue;
            var owner = r.Groups[1].Value;
            var name = r.Groups[2].Value;
            var d = Desc.Match(part);
            var desc = d.Success ? Clean(d.Groups["d"].Value) : "";
            var t = Today.Match(part);
            var title = owner + "/" + name;
            items.Add(new Item("github-trending", title, owner, "https://github.com/" + title, desc, null,
                t.Success ? Num(t.Groups[1].Value) : 0, "stars gained today",
                Num(Clean(r.Groups["inner"].Value)), "stars in all",
                subject.Hits(name + " " + desc)));
        }
        return items.OrderByDescending(i => i.Main).ToList();
    }

    public static async Task<SourceResult> FetchTrendingAsync(HttpClient http, Subject subject)
    {
        try
        {
            var html = await http.GetStringAsync(TrendingAddress);
            var items = ParseTrending(html, subject);
            if (items.Count == 0)
                return new SourceResult("github-trending", true, "reachable, but NO repository could be read from the page: its shape has probably changed. Nothing is listed.", items);
            return new SourceResult("github-trending", true,
                $"reachable. The page \"Trending today\" holds {items.Count} repositories, all of them read; {items.Count(i => i.Hits.Count > 0)} have a subject word in the name or description.",
                items);
        }
        catch (Exception e)
        {
            return new SourceResult("github-trending", false, "NOT reachable: " + e.Message, Array.Empty<Item>());
        }
    }

    public static string NewAddress(DateTimeOffset since, int minStars) =>
        "https://api.github.com/search/repositories?sort=stars&order=desc&per_page=100&q=" +
        Uri.EscapeDataString($"created:>={since.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ} stars:>={minStars}");

    public static List<Item> ParseNew(string json, Subject subject)
    {
        using var doc = JsonDocument.Parse(json);
        var items = new List<Item>();
        foreach (var r in doc.RootElement.GetProperty("items").EnumerateArray())
        {
            string S(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var full = S("full_name");
            var desc = S("description");
            DateTimeOffset? when = DateTimeOffset.TryParse(S("created_at"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var w) ? w : null;
            var stars = r.TryGetProperty("stargazers_count", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
            items.Add(new Item("github-new", full, full.Split('/')[0], S("html_url"), desc, when,
                stars, "stars", 0, "", subject.Hits(full.Split('/').Last() + " " + desc)));
        }
        return items.OrderByDescending(i => i.Main).ToList();
    }

    public static async Task<SourceResult> FetchNewAsync(HttpClient http, Subject subject, DateTimeOffset since, int minStars)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, NewAddress(since, minStars));
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            var token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");   // present on GitHub's own computers; not needed on a PC
            if (!string.IsNullOrWhiteSpace(token)) req.Headers.Authorization = new("Bearer", token);
            using var res = await http.SendAsync(req);
            res.EnsureSuccessStatusCode();
            var items = ParseNew(await res.Content.ReadAsStringAsync(), subject);
            return new SourceResult("github-new", true,
                $"reachable. Repositories created inside the window with at least {minStars} stars: {items.Count} (the first 100 by stars are read); {items.Count(i => i.Hits.Count > 0)} have a subject word in the name or description.",
                items);
        }
        catch (Exception e)
        {
            return new SourceResult("github-new", false, "NOT reachable: " + e.Message, Array.Empty<Item>());
        }
    }
}
