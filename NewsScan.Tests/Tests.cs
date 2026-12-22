using NewsScan;
using Xunit;

namespace NewsScan.Tests;

// The three files in the folder fixtures are cut from real answers of the three sources, taken on 22 Dec 2026.

public static class Fx
{
    public static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", name));
    public static Subject Words(params string[] w) => new(w);
    public static readonly Subject Usual = Words("agent", "agents", "coding", "claude", "claude code", "llm", "opus", "sonnet", "anthropic", "swe-bench");

    public static Item Story(string title, string url, int points = 200) =>
        new("hackernews", title, "someone", url, "", null, points, "points", 10, "comments", Array.Empty<string>(), "https://news.ycombinator.com/item?id=1");
    public static Item Repo(string full, int today = 500, string source = "github-trending") =>
        new(source, full, full.Split('/')[0], "https://github.com/" + full, "", null, today, "stars gained today", 1000, "stars in all", Array.Empty<string>());
    public static Item Paper(string title, string id) =>
        new("arxiv", title, "A. Author", "https://arxiv.org/abs/" + id, "", null, 3, "subject-word score", 0, "", Array.Empty<string>());
}

public class SubjectTests
{
    [Fact]
    public void A_word_matches_only_as_a_whole_word()
    {
        var s = Fx.Words("agent");
        Assert.Single(s.Hits("A new coding agent for the terminal"));
        Assert.Empty(s.Hits("Better management of reagents"));     // "agent" is inside both words, and must not count
    }

    [Fact]
    public void Capital_letters_do_not_matter()
    {
        Assert.Single(Fx.Words("llm").Hits("LLM prices fall again"));
    }

    [Fact]
    public void A_phrase_matches_with_a_space_or_a_hyphen_between_its_words()
    {
        var s = Fx.Words("claude code");
        Assert.Single(s.Hits("What I learned from Claude Code"));
        Assert.Single(s.Hits("claude-code tips"));
        Assert.Empty(s.Hits("Claude wrote the code"));
    }

    [Fact]
    public void Notes_and_empty_lines_in_the_file_are_not_words()
    {
        var s = new Subject(new[] { "# a note", "", "  ", "agent" });
        Assert.Equal(1, s.Count);
    }

    [Fact]
    public void Each_word_is_reported_once_and_empty_text_gives_nothing()
    {
        Assert.Single(Fx.Words("agent").Hits("agent, agent and agent"));
        Assert.Empty(Fx.Words("agent").Hits(null));
    }
}

public class HackerNewsTests
{
    [Fact]
    public void A_real_answer_is_read_story_by_story()
    {
        var (items, pages) = HackerNews.Parse(Fx.Read("hn.json"), Fx.Usual);
        Assert.Equal(3, items.Count);
        Assert.Equal(1, pages);
        var second = items[1];
        Assert.Equal("Opus 5.6 and Sonnet 5.6", second.Title);
        Assert.Equal(1192, second.Main);
        Assert.Equal("points", second.MainLabel);
        Assert.Equal(1288, second.Extra);
        Assert.Equal("https://news.ycombinator.com/item?id=50995718", second.DiscussUrl);
        Assert.Equal(new[] { "opus", "sonnet" }, second.Hits);
        Assert.Empty(items[0].Hits);        // the biggest story of that day has no subject word in its title
    }

    [Fact]
    public void A_story_without_a_link_points_to_its_own_discussion()
    {
        const string json = """{"hits":[{"author":"x","created_at_i":1798000000,"num_comments":5,"objectID":"42","points":150,"title":"Ask HN: which coding agent?","url":null}],"nbPages":1}""";
        var (items, _) = HackerNews.Parse(json, Fx.Usual);
        Assert.Equal("https://news.ycombinator.com/item?id=42", items[0].Url);
    }

    [Fact]
    public void The_address_asks_the_service_itself_for_the_date_and_the_points()
    {
        var a = HackerNews.Address(DateTimeOffset.FromUnixTimeSeconds(1798000000), 100, 0);
        Assert.Contains("tags=story", a);
        Assert.Contains(Uri.EscapeDataString("created_at_i>1798000000,points>=100"), a);
    }
}

public class GitHubTests
{
    [Fact]
    public void Two_repositories_of_a_real_Trending_page_are_read()
    {
        var items = GitHub.ParseTrending(Fx.Read("trending.html"), Fx.Usual);
        Assert.Equal(2, items.Count);
        Assert.Equal("NVIDIA/NOCA", items[0].Title);
        Assert.Equal(3282, items[0].Main);                  // "3,282 stars today": the comma is not part of the number
        Assert.Equal("stars gained today", items[0].MainLabel);
        Assert.True(items[0].Extra > 3282);                 // stars in all
        Assert.Equal("https://github.com/NVIDIA/NOCA", items[0].Url);
        Assert.Contains("agent", items[0].Hits);
        Assert.Equal("google/GNM", items[1].Title);
        Assert.Equal(2300, items[1].Main);
    }

    [Fact]
    public void A_page_of_another_shape_gives_an_empty_list_and_no_crash()
    {
        Assert.Empty(GitHub.ParseTrending("<html><body><div class=\"new-design\">nothing we know</div></body></html>", Fx.Usual));
    }

    [Fact]
    public void New_repositories_are_read_from_the_search_answer()
    {
        const string json = """{"items":[{"full_name":"someone/small-agent","html_url":"https://github.com/someone/small-agent","description":"A tiny coding agent","created_at":"2026-12-22T05:00:00Z","stargazers_count":72},{"full_name":"other/thing","html_url":"https://github.com/other/thing","description":null,"created_at":"2026-12-22T06:00:00Z","stargazers_count":300}]}""";
        var items = GitHub.ParseNew(json, Fx.Usual);
        Assert.Equal("other/thing", items[0].Title);        // ordered by stars
        Assert.Empty(items[0].Hits);
        Assert.Equal(72, items[1].Main);
        Assert.Contains("coding", items[1].Hits);
    }

    [Fact]
    public void The_search_address_carries_the_date_and_the_least_stars()
    {
        var a = GitHub.NewAddress(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero), 50);
        Assert.Contains(Uri.EscapeDataString("created:>=2026-12-21T10:00:00Z stars:>=50"), a);
    }
}

public class ArxivTests
{
    [Fact]
    public void Three_papers_of_a_real_answer_are_read()
    {
        var items = Arxiv.Parse(Fx.Read("arxiv.xml"), Fx.Usual);
        Assert.Equal(3, items.Count);
        Assert.Equal("Atlas: Persistent Spatial Memory for Map-Grounded World Generation", items[0].Title);
        Assert.Equal("https://arxiv.org/abs/2612.35528", items[0].Url);     // without the "v1" at the end
        Assert.EndsWith("others", items[0].Who);                            // more than two authors
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 18, 59, 59, TimeSpan.Zero), items[0].When);
    }

    [Fact]
    public void The_score_counts_a_word_in_the_title_three_times_and_in_the_abstract_once()
    {
        const string xml = """
            <feed xmlns="http://www.w3.org/2005/Atom"><entry>
              <id>http://arxiv.org/abs/2612.00001v2</id>
              <title>Coding   agents
                 under test</title>
              <summary>We study an LLM that writes code.</summary>
              <published>2026-12-22T01:00:00Z</published>
              <author><name>Ann One</name></author><author><name>Bob Two</name></author>
              <link href="https://arxiv.org/abs/2612.00001v2" rel="alternate" type="text/html"/>
            </entry></feed>
            """;
        var p = Arxiv.Parse(xml, Fx.Usual)[0];
        Assert.Equal("Coding agents under test", p.Title);                  // line breaks inside a title are closed up
        Assert.Equal(2 * 3 + 1, p.Main);                                    // "coding" and "agents" in the title, "llm" in the abstract
        Assert.Equal("Ann One, Bob Two", p.Who);
        Assert.Equal("https://arxiv.org/abs/2612.00001", p.Url);
    }

    [Fact]
    public void The_address_names_the_four_sections_newest_first()
    {
        var a = Arxiv.Address(400);
        Assert.Contains("cat:cs.AI+OR+cat:cs.SE+OR+cat:cs.CL+OR+cat:cs.MA", a);
        Assert.Contains("sortBy=submittedDate&sortOrder=descending", a);
    }
}

public class CrossSourceTests
{
    [Fact]
    public void A_story_that_links_to_a_repository_joins_it()
    {
        var hits = CrossSource.Find(
            new[] { Fx.Story("Show HN: a harness for agents", "https://github.com/acme/harness9") },
            new[] { Fx.Repo("acme/harness9") },
            Array.Empty<Item>());
        Assert.Single(hits);
        Assert.Equal("acme/harness9", hits[0].What);
        Assert.Equal(2, hits[0].Items.Count);
    }

    [Fact]
    public void A_story_that_links_to_a_paper_joins_it()
    {
        var hits = CrossSource.Find(
            new[] { Fx.Story("Senior engineers and agents", "https://arxiv.org/abs/2612.35119") },
            Array.Empty<Item>(),
            new[] { Fx.Paper("Senior SWE-bench", "2612.35119") });
        Assert.Single(hits);
    }

    [Fact]
    public void A_repository_whose_name_stands_in_a_papers_title_joins_it()
    {
        var hits = CrossSource.Find(
            Array.Empty<Item>(),
            new[] { Fx.Repo("NVIDIA/NOCA") },
            new[] { Fx.Paper("Open Computer Agent (NOCA): Secure, Scalable Computer Use", "2612.29645") });
        Assert.Single(hits);
        Assert.Contains("paper", hits[0].Why);
    }

    [Fact]
    public void A_repository_named_like_an_ordinary_word_joins_nothing()
    {
        var hits = CrossSource.Find(
            new[] { Fx.Story("4k malicious agent skills found", "https://example.org/report") },
            new[] { Fx.Repo("MengTo/Skills") },
            Array.Empty<Item>());
        Assert.Empty(hits);
    }

    [Fact]
    public void The_same_repository_in_both_GitHub_lists_is_not_two_sources()
    {
        var hits = CrossSource.Find(
            Array.Empty<Item>(),
            new[] { Fx.Repo("acme/harness9"), Fx.Repo("acme/harness9", 80, "github-new") },
            Array.Empty<Item>());
        Assert.Empty(hits);
    }
}

public class BriefTests
{
    private static SourceResult Src(string name, params Item[] items) => new(name, true, "reachable.", items);

    [Fact]
    public void The_brief_says_how_each_source_was_read_and_that_X_was_not()
    {
        var hn = Enumerable.Range(1, 8).Select(n => Fx.Story("Agent story " + n, "https://example.org/" + n, 1000 - n) with { Hits = new[] { "agent" } }).ToArray();
        var md = Brief.Markdown(new DateTimeOffset(2026, 12, 22, 11, 0, 0, TimeSpan.Zero), 24, 5,
            new[] { Src("hackernews", hn), Src("github-trending"), Src("github-new"), new SourceResult("arxiv", false, "NOT reachable: timeout", Array.Empty<Item>()) },
            Array.Empty<CrossHit>());
        Assert.Contains("15:00 Tbilisi time", md);                      // 11:00 world time is 15:00 in Tbilisi
        Assert.Contains("**arXiv**: NOT reachable: timeout", md);
        Assert.Contains("**X**: not read by this program", md);
        Assert.Contains("5. [Agent story 5]", md);
        Assert.DoesNotContain("6. [Agent story 6]", md);                // "top 5" means five
        Assert.Contains("Nothing was found in two sources", md);
    }

    [Fact]
    public void The_file_for_the_bot_holds_every_story_not_only_the_top_five()
    {
        var hn = Enumerable.Range(1, 8).Select(n => Fx.Story("Story " + n, "https://example.org/" + n)).ToArray();
        var json = Brief.Json(DateTimeOffset.UtcNow, 24,
            new[] { Src("hackernews", hn), Src("github-trending"), Src("github-new"), Src("arxiv") }, Array.Empty<CrossHit>());
        Assert.Contains("Story 8", json);
        Assert.Contains("\"made_by\": \"a program, no AI\"", json);
    }
}
