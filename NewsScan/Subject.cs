using System.Text.RegularExpressions;

namespace NewsScan;

/// <summary>The list of subject words, and the one rule for "does this text match".</summary>
public sealed class Subject
{
    private readonly List<(string Word, Regex Pattern)> _words = new();

    public Subject(IEnumerable<string> lines)
    {
        foreach (var raw in lines)
        {
            var w = raw.Trim();
            if (w.Length == 0 || w.StartsWith('#')) continue;
            // Whole word: "agent" must not match inside "reagent" or "management".
            var p = new Regex(@"(?<![A-Za-z0-9])" + Regex.Escape(w).Replace(@"\ ", @"[\s\-]+") + @"(?![A-Za-z0-9])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            _words.Add((w.ToLowerInvariant(), p));
        }
    }

    public static Subject FromFile(string path) => new(File.ReadAllLines(path));

    public int Count => _words.Count;

    /// <summary>The subject words found in the text, each once, in the order of the file.</summary>
    public IReadOnlyList<string> Hits(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
        return _words.Where(w => w.Pattern.IsMatch(text)).Select(w => w.Word).ToList();
    }
}
