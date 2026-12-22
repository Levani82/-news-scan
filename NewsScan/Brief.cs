using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace NewsScan;

/// <summary>Writes the result twice: brief.md for a person, brief.json for a bot.</summary>
public static class Brief
{
    public static readonly TimeSpan Tbilisi = TimeSpan.FromHours(4);   // Georgia has no summer time

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..max].TrimEnd() + "...";
    private static string Name(string source) => source switch
    {
        "hackernews" => "Hacker News",
        "github-trending" => "GitHub Trending",
        "github-new" => "GitHub, new",
        "arxiv" => "arXiv",
        _ => source,
    };

    private static string Line(Item i)
    {
        var sb = new StringBuilder();
        sb.Append('[').Append(i.Title.Replace("[", "(").Replace("]", ")")).Append("](").Append(i.Url).Append(')');
        if (i.Who.Length > 0 && !i.Title.StartsWith(i.Who + "/")) sb.Append(" by ").Append(i.Who);
        var n = i.Main.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        sb.Append(": ").Append(i.MainLabel.StartsWith("subject-word") ? i.MainLabel + " " + n : n + " " + i.MainLabel);
        if (i.ExtraLabel.Length > 0) sb.Append(", ").Append(i.Extra.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)).Append(' ').Append(i.ExtraLabel);
        if (i.DiscussUrl.Length > 0 && i.DiscussUrl != i.Url) sb.Append(" ([discussion](").Append(i.DiscussUrl).Append("))");
        if (i.Summary.Length > 0) sb.Append(". ").Append(Cut(i.Summary, 200));
        if (i.Hits.Count > 0) sb.Append(" _(words: ").Append(string.Join(", ", i.Hits.Take(5))).Append(")_");
        return sb.ToString();
    }

    public static string Markdown(DateTimeOffset now, int hours, int top, IReadOnlyList<SourceResult> sources, IReadOnlyList<CrossHit> cross)
    {
        var sb = new StringBuilder();
        var local = now.ToOffset(Tbilisi);
        sb.AppendLine("# News scan: AI agents and AI coding tools");
        sb.AppendLine();
        sb.AppendLine($"Made on {local:yyyy-MM-dd} at {local:HH:mm} Tbilisi time by a program. No AI wrote or chose anything here. Window: the last {hours} hours.");
        sb.AppendLine();
        sb.AppendLine("## How each source was read");
        sb.AppendLine();
        foreach (var s in sources) sb.AppendLine($"- **{Name(s.Source)}**: {s.Status}");
        sb.AppendLine("- **X**: not read by this program. X gives programs no free door.");
        sb.AppendLine();

        sb.AppendLine("## Seen in more than one source");
        sb.AppendLine();
        if (cross.Count == 0) sb.AppendLine("Nothing was found in two sources by the program's three rules (a story links to a repository; a story links to a paper; a repository's name stands in a title).");
        foreach (var c in cross)
        {
            sb.AppendLine($"- **{c.What}** ({c.Why})");
            foreach (var i in c.Items) sb.AppendLine($"  - {Name(i.Source)}: {Line(i)}");
        }
        sb.AppendLine();

        void Section(string title, IEnumerable<Item> items, string empty)
        {
            sb.AppendLine("## " + title);
            sb.AppendLine();
            var list = items.Take(top).ToList();
            if (list.Count == 0) sb.AppendLine(empty);
            for (var n = 0; n < list.Count; n++) sb.AppendLine($"{n + 1}. {Line(list[n])}");
            sb.AppendLine();
        }

        SourceResult Get(string name) => sources.First(s => s.Source == name);
        var hn = Get("hackernews");
        Section($"Hacker News: top {top} by points, with a subject word in the title", hn.Items.Where(i => i.Hits.Count > 0), "None.");
        Section($"Hacker News: the {top} biggest stories WITHOUT a subject word in the title (judge these yourself)", hn.Items.Where(i => i.Hits.Count == 0), "None.");
        Section($"GitHub Trending: top {top} by stars gained today, with a subject word", Get("github-trending").Items.Where(i => i.Hits.Count > 0), "None.");
        Section($"GitHub, created inside the window: top {top} by stars, with a subject word", Get("github-new").Items.Where(i => i.Hits.Count > 0), "None.");
        Section($"arXiv: top {top} by subject-word score (not popularity)", Get("arxiv").Items.Where(i => i.Hits.Count > 0), "None.");
        return sb.ToString();
    }

    public static string Json(DateTimeOffset now, int hours, IReadOnlyList<SourceResult> sources, IReadOnlyList<CrossHit> cross)
    {
        var data = new
        {
            made_at = now.ToOffset(Tbilisi).ToString("yyyy-MM-ddTHH:mm:sszzz"),
            window_hours = hours,
            made_by = "a program, no AI",
            sources = sources.Select(s => new
            {
                source = s.Source,
                reachable = s.Reachable,
                status = s.Status,
                // arXiv gives hundreds of papers a day; the bot's file keeps the 40 with the highest score.
                items = (s.Source == "arxiv" ? s.Items.Take(40) : s.Items).Select(i => new
                {
                    title = i.Title, who = i.Who, url = i.Url, discussion = i.DiscussUrl, summary = Cut(i.Summary, 600),
                    when = i.When?.ToOffset(Tbilisi).ToString("yyyy-MM-ddTHH:mm:sszzz"),
                    number = i.Main, number_is = i.MainLabel, second_number = i.Extra, second_number_is = i.ExtraLabel,
                    subject_words = i.Hits,
                }),
            }),
            seen_in_more_than_one_source = cross.Select(c => new { what = c.What, why = c.Why, urls = c.Items.Select(i => i.Url) }),
        };
        return JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}
