namespace NewsScan;

/// <summary>One finding from one source. "Main" is the number that source is ordered by.</summary>
public sealed record Item(
    string Source,          // "hackernews", "github-trending", "github-new", "arxiv"
    string Title,
    string Who,             // author, owner or first authors
    string Url,             // the thing itself
    string Summary,         // the source's own text about it (may be empty)
    DateTimeOffset? When,
    int Main, string MainLabel,
    int Extra, string ExtraLabel,
    IReadOnlyList<string> Hits,   // the subject words found; empty = no match
    string DiscussUrl = "");

/// <summary>What one source gave, and one honest sentence about how it was read.</summary>
public sealed record SourceResult(string Source, bool Reachable, string Status, IReadOnlyList<Item> Items);

public sealed record CrossHit(string What, IReadOnlyList<Item> Items, string Why);
