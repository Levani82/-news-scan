using System.Text.RegularExpressions;

namespace NewsScan;

/// <summary>
/// "Seen in more than one source", by three plain rules. No AI: a rule either fits or it does not.
/// </summary>
public static class CrossSource
{
    // Repository names that are ordinary words would "match" half of all titles. They are never used for rule 3.
    private static readonly HashSet<string> TooCommon = new(StringComparer.OrdinalIgnoreCase)
    {
        "skills", "skill", "agent", "agents", "tools", "tool", "awesome", "claude", "codex", "cursor", "gemini", "prompts",
        "docs", "main", "core", "data", "code", "open", "test", "demo", "next", "chat", "book", "notes", "course",
    };

    private static readonly Regex GitHubRepo = new(@"github\.com/([^/\s?#]+)/([^/\s?#]+)", RegexOptions.IgnoreCase);
    private static readonly Regex ArxivId = new(@"arxiv\.org/(?:abs|pdf)/(\d{4}\.\d{4,5})", RegexOptions.IgnoreCase);

    public static List<CrossHit> Find(IReadOnlyList<Item> hackerNews, IReadOnlyList<Item> gitHub, IReadOnlyList<Item> arxiv)
    {
        var found = new List<CrossHit>();

        foreach (var repo in gitHub.GroupBy(g => g.Title, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
        {
            var group = new List<Item> { repo };
            var why = new List<string>();
            var name = repo.Title.Split('/').Last();

            // Rule 1: a Hacker News story links straight to this repository.
            foreach (var s in hackerNews)
            {
                var m = GitHubRepo.Match(s.Url);
                if (m.Success && string.Equals(m.Groups[1].Value + "/" + m.Groups[2].Value, repo.Title, StringComparison.OrdinalIgnoreCase))
                {
                    group.Add(s);
                    why.Add("a Hacker News story links to the repository");
                }
            }
            // Rule 3: the repository's name stands as a whole word in a story's or a paper's title.
            if (name.Length >= 4 && !TooCommon.Contains(name))
            {
                var word = new Regex(@"(?<![A-Za-z0-9])" + Regex.Escape(name) + @"(?![A-Za-z0-9])", RegexOptions.IgnoreCase);
                foreach (var s in hackerNews.Where(s => !group.Contains(s) && word.IsMatch(s.Title)))
                {
                    group.Add(s);
                    why.Add("the repository's name stands in a Hacker News title");
                }
                foreach (var p in arxiv.Where(p => word.IsMatch(p.Title)))
                {
                    group.Add(p);
                    why.Add("the repository's name stands in a paper's title");
                }
            }
            if (group.Select(i => Family(i.Source)).Distinct().Count() > 1)
                found.Add(new CrossHit(repo.Title, group, string.Join("; ", why.Distinct())));
        }

        // Rule 2: a Hacker News story links straight to a paper of the list.
        foreach (var p in arxiv)
        {
            var id = ArxivId.Match(p.Url);
            if (!id.Success) continue;
            var stories = hackerNews.Where(s => { var m = ArxivId.Match(s.Url); return m.Success && m.Groups[1].Value == id.Groups[1].Value; }).ToList();
            if (stories.Count == 0 || found.Any(f => f.Items.Contains(p))) continue;
            found.Add(new CrossHit(p.Title, new List<Item> { p }.Concat(stories).ToList(), "a Hacker News story links to the paper"));
        }
        return found;
    }

    /// <summary>The two GitHub lists count as one source.</summary>
    private static string Family(string source) => source.StartsWith("github") ? "github" : source;
}
