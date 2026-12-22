using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace NewsScan;

/// <summary>
/// arXiv through its public data door. arXiv has no likes, stars or points, so there is nothing to order by
/// except how many subject words a paper carries. The brief says so.
/// </summary>
public static class Arxiv
{
    public static readonly string[] Sections = { "cs.AI", "cs.SE", "cs.CL", "cs.MA" };

    public static string Address(int max) =>
        "https://export.arxiv.org/api/query?search_query=" + string.Join("+OR+", Sections.Select(s => "cat:" + s)) +
        "&sortBy=submittedDate&sortOrder=descending&max_results=" + max;

    public static List<Item> Parse(string xml, Subject subject)
    {
        XNamespace a = "http://www.w3.org/2005/Atom";
        var items = new List<Item>();
        foreach (var e in XDocument.Parse(xml).Root!.Elements(a + "entry"))
        {
            string One(string name) => Regex.Replace(e.Element(a + name)?.Value ?? "", @"\s+", " ").Trim();
            var title = One("title");
            var summary = One("summary");
            var authors = e.Elements(a + "author").Select(x => x.Element(a + "name")?.Value.Trim() ?? "").Where(x => x.Length > 0).ToList();
            var who = authors.Count == 0 ? "" : authors.Count <= 2 ? string.Join(", ", authors) : authors[0] + " and " + (authors.Count - 1) + " others";
            var link = e.Elements(a + "link").FirstOrDefault(l => (string?)l.Attribute("rel") == "alternate")?.Attribute("href")?.Value ?? One("id");
            link = Regex.Replace(link, @"v\d+$", "");
            DateTimeOffset? when = DateTimeOffset.TryParse(One("published"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var w) ? w : null;
            var inTitle = subject.Hits(title);
            var inSummary = subject.Hits(summary);
            var hits = inTitle.Concat(inSummary).Distinct().ToList();
            // The only "number" a paper has here: 3 for each subject word in the title, 1 for each in the abstract.
            items.Add(new Item("arxiv", title, who, link, summary, when,
                inTitle.Count * 3 + inSummary.Count, "subject-word score", 0, "", hits));
        }
        return items;
    }

    public static async Task<SourceResult> FetchAsync(HttpClient http, Subject subject, DateTimeOffset since, int top)
    {
        try
        {
            const int max = 400;
            var all = Parse(await http.GetStringAsync(Address(max)), subject);
            var inside = all.Where(i => i.When >= since).ToList();
            var note = "";
            if (inside.Count(i => i.Hits.Count > 0) < top)
            {
                // Weekends and holidays: arXiv takes no new papers, so look three days back and say so.
                since = since.AddHours(-48);
                inside = all.Where(i => i.When >= since).ToList();
                note = " Fewer than " + top + " matching papers were inside the window, so it was widened by 48 hours.";
            }
            var ordered = inside.OrderByDescending(i => i.Main).ThenByDescending(i => i.When).ToList();
            return new SourceResult("arxiv", true,
                $"reachable. The newest {all.Count} papers of the sections {string.Join(", ", Sections)} were read; {inside.Count} were submitted inside the window; {inside.Count(i => i.Hits.Count > 0)} have a subject word.{note} arXiv has no likes or votes: the order is the count of subject words (3 for each in the title, 1 for each in the abstract), not popularity.",
                ordered);
        }
        catch (Exception e)
        {
            return new SourceResult("arxiv", false, "NOT reachable: " + e.Message, Array.Empty<Item>());
        }
    }
}
