using System.Text;
using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// Normalises job titles and descriptions so that the same role written by
/// different agencies ("Senior C# Developer - Remote - £70k" vs
/// "Senior .NET Software Engineer") compares as similar.
/// </summary>
public static partial class Text
{
    private static readonly HashSet<string> TitleNoise = new(StringComparer.Ordinal)
    {
        "remote", "hybrid", "onsite", "on", "site", "urgent", "immediate", "start", "perm",
        "permanent", "contract", "contractor", "fulltime", "full", "time", "part", "job", "role",
        "opportunity", "wfh", "uk", "the", "a", "an", "and", "or", "to", "in", "of", "for", "with",
        "up", "k", "per", "annum", "day", "rate", "outside", "inside", "ir35", "days", "week", "x",
    };

    private static readonly HashSet<string> Stopwords = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "and", "or", "to", "in", "of", "for", "with", "on", "at", "is", "are", "be",
        "will", "you", "your", "we", "our", "this", "that", "as", "by", "from", "it", "their", "they",
        "have", "has", "who", "us", "can", "into", "within", "across",
    };

    /// <summary>Lower-cases, maps tech synonyms to one token and removes punctuation.</summary>
    public static string Canonicalise(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";
        var s = input.ToLowerInvariant();
        s = s.Replace("c++", " cpp ")
             .Replace("asp.net", " aspdotnet ")
             .Replace(".net", " dotnet ")
             .Replace("c#", " csharp ")
             .Replace("f#", " fsharp ")
             .Replace("node.js", " nodejs ")
             .Replace("vue.js", " vuejs ")
             .Replace("react.js", " react ")
             .Replace("next.js", " nextjs ");
        s = SalaryPattern().Replace(s, " ");
        s = NonWord().Replace(s, " ");
        return Whitespace().Replace(s, " ").Trim();
    }

    /// <summary>Title tokens with role synonyms merged and noise words removed.</summary>
    public static IReadOnlySet<string> TitleTokens(string? title)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in Canonicalise(title).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var t = raw switch
            {
                "engineer" or "developer" or "programmer" or "dev" or "engineers" or "developers" => "dev",
                "sr" or "snr" => "senior",
                "jr" or "jnr" or "graduate" or "grad" or "entry" => "junior",
                "intermediate" or "midlevel" => "mid",
                // UK adverts use "C#" and ".NET" interchangeably for the same stack.
                "csharp" => "dotnet",
                _ => raw,
            };
            if (t == "software") continue; // "Software Engineer" == "Engineer" in a title
            if (TitleNoise.Contains(t) || t.All(char.IsDigit)) continue;
            tokens.Add(t);
        }
        return tokens;
    }

    /// <summary>Word 3-grams ("shingles") used to compare advert text.</summary>
    public static IReadOnlySet<string> Shingles(string? text, int size = 3)
    {
        var words = Canonicalise(text)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !Stopwords.Contains(w))
            .ToArray();
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (words.Length == 0) return set;
        if (words.Length < size)
        {
            set.Add(string.Join(' ', words));
            return set;
        }
        var sb = new StringBuilder();
        for (var i = 0; i <= words.Length - size; i++)
        {
            sb.Clear();
            for (var j = 0; j < size; j++)
            {
                if (j > 0) sb.Append(' ');
                sb.Append(words[i + j]);
            }
            set.Add(sb.ToString());
        }
        return set;
    }

    /// <summary>Jaccard similarity: |A ∩ B| / |A ∪ B|, 0 when both are empty.</summary>
    public static double Jaccard(IReadOnlySet<string> a, IReadOnlySet<string> b)
    {
        if (a.Count == 0 && b.Count == 0) return 0;
        var (small, large) = a.Count <= b.Count ? (a, b) : (b, a);
        var intersection = small.Count(large.Contains);
        var union = a.Count + b.Count - intersection;
        return union == 0 ? 0 : (double)intersection / union;
    }

    /// <summary>Normalised company/poster name for grouping reposts by the same advertiser.</summary>
    public static string PosterKey(string? company)
    {
        // Job boards spell one advertiser differently ("Spectrum IT" on one, "Spectrum IT
        // Recruitment" on another), so trailing legal and trade words are stripped until none is left.
        var s = Canonicalise(company).Trim();
        bool stripped;
        do
        {
            stripped = false;
            foreach (var suffix in PosterSuffixes)
            {
                if (s.EndsWith(suffix, StringComparison.Ordinal) && s.Length > suffix.Length)
                {
                    s = s[..^suffix.Length].TrimEnd();
                    stripped = true;
                }
            }
        } while (stripped);
        return s;
    }

    private static readonly string[] PosterSuffixes =
        [" limited", " ltd", " plc", " llp", " uk", " group", " recruitment", " solutions", " technology", " resourcing", " talent partners"];

    [GeneratedRegex(@"£\s?\d[\d,\.]*\s?k?")]
    private static partial Regex SalaryPattern();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonWord();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
