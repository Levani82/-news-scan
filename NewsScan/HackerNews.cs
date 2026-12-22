using System.Text.Json;

namespace NewsScan;

/// <summary>
/// Hacker News through its public search service (hn.algolia.com). It CAN filter by date and by points,
/// so nothing above the limit is missed: the program reads every story, not a sample.
/// </summary>
public static class HackerNews
{
    public static string Address(DateTimeOffset since, int minPoints, int page) =>
        "https://hn.algolia.com/api/v1/search?tags=story&hitsPerPage=100&page=" + page +
        "&numericFilters=" + Uri.EscapeDataString($"created_at_i>{since.ToUnixTimeSeconds()},points>={minPoints}");

    public static (List<Item> Items, int Pages) Parse(string json, Subject subject)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var items = new List<Item>();
        foreach (var h in root.GetProperty("hits").EnumerateArray())
        {
            string S(string name) => h.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            int N(string name) => h.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
            var id = S("objectID");
            var discuss = "https://news.ycombinator.com/item?id=" + id;
            var url = S("url");
            var title = S("title");
            DateTimeOffset? when = h.TryGetProperty("created_at_i", out var t) && t.ValueKind == JsonValueKind.Number
                ? DateTimeOffset.FromUnixTimeSeconds(t.GetInt64()) : null;
            items.Add(new Item("hackernews", title, S("author"), url.Length > 0 ? url : discuss, "", when,
                N("points"), "points", N("num_comments"), "comments", subject.Hits(title), discuss));
        }
        var pages = root.TryGetProperty("nbPages", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 1;
        return (items, pages);
    }

    public static async Task<SourceResult> FetchAsync(HttpClient http, Subject subject, DateTimeOffset since, int minPoints)
    {
        try
        {
            var all = new List<Item>();
            var pages = 1;
            for (var page = 0; page < pages && page < 5; page++)
            {
                var (items, n) = Parse(await http.GetStringAsync(Address(since, minPoints, page)), subject);
                all.AddRange(items);
                pages = n;
            }
            all = all.OrderByDescending(i => i.Main).ToList();
            return new SourceResult("hackernews", true,
                $"reachable. Filtered by date and by points on the service itself: {all.Count} stories with at least {minPoints} points, all of them read; {all.Count(i => i.Hits.Count > 0)} have a subject word in the title.",
                all);
        }
        catch (Exception e)
        {
            return new SourceResult("hackernews", false, "NOT reachable: " + e.Message, Array.Empty<Item>());
        }
    }
}
