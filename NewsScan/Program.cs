using System.Text;
using NewsScan;

// The news scan: three open sources, read the same way every time. No AI in this program.
//   dotnet run                      -> writes out\latest.md, out\latest.json and out\brief-<date>.md
//   dotnet run -- --hours 168 --top 10 --min-points 300     (a weekly scan)

string Arg(string name, string fallback)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}

var hours = int.Parse(Arg("--hours", "24"));
var top = int.Parse(Arg("--top", "5"));
var minPoints = int.Parse(Arg("--min-points", "100"));
var minStars = int.Parse(Arg("--min-stars", "50"));
var outDir = Path.GetFullPath(Arg("--out", "out"));
var subjectFile = Arg("--subject", Path.Combine(AppContext.BaseDirectory, "subject.txt"));

var subject = Subject.FromFile(subjectFile);
var now = DateTimeOffset.UtcNow;
var since = now.AddHours(-hours);

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("newsscan/1.0");

Console.WriteLine($"News scan: last {hours} hours, {subject.Count} subject words, top {top} per source.");
var hn = await HackerNews.FetchAsync(http, subject, since, minPoints);
var trending = await GitHub.FetchTrendingAsync(http, subject);
var fresh = await GitHub.FetchNewAsync(http, subject, since, minStars);
var arxiv = await Arxiv.FetchAsync(http, subject, since, top);
var sources = new[] { hn, trending, fresh, arxiv };
foreach (var s in sources) Console.WriteLine($"  {s.Source}: {(s.Reachable ? "ok" : "FAILED")}, {s.Items.Count} read, {s.Items.Count(i => i.Hits.Count > 0)} match");

var cross = CrossSource.Find(hn.Items, trending.Items.Concat(fresh.Items).ToList(), arxiv.Items);
Console.WriteLine($"  seen in more than one source: {cross.Count}");

Directory.CreateDirectory(outDir);
var utf8 = new UTF8Encoding(false);
var md = Brief.Markdown(now, hours, top, sources, cross);
var json = Brief.Json(now, hours, sources, cross);
var day = now.ToOffset(Brief.Tbilisi).ToString("yyyy-MM-dd");
File.WriteAllText(Path.Combine(outDir, "latest.md"), md, utf8);
File.WriteAllText(Path.Combine(outDir, "latest.json"), json, utf8);
File.WriteAllText(Path.Combine(outDir, $"brief-{day}.md"), md, utf8);
Console.WriteLine("Written: " + Path.Combine(outDir, "latest.md"));

// A scan in which no source answered is a failed run: say so to whoever started it (the timetable shows it red).
return sources.Any(s => s.Reachable) ? 0 : 1;
