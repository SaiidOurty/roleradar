using System.IO.Compression;
using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// Words to check for spelling (round 4, PR 10): words not in a British English word list, shown as "Check these words"
/// and never marked, since a list can't know every real word. The list is SCOWL's en_GB-ise at size 60 (109,550 words,
/// version 2026.02.25), embedded from CvReview/Data with its copyright notice beside it (README_en_GB-ise.txt).
/// Skipped: the name and contact lines at the top, capitalised words (names, places, products) other than the first word
/// of a bullet, skills Role Radar reads in adverts, common tech words, links, email addresses and words under 3 letters.
/// </summary>
public static partial class CvSpelling
{
    /// <summary>The most words listed, most frequent first, so a CV full of them gets a short note.</summary>
    public const int Shown = 10;

    /// <summary>Shortest word checked: two-letter words are mostly abbreviations.</summary>
    private const int MinLength = 3;

    private static readonly Lazy<HashSet<string>> Dictionary = new(Load);

    /// <summary>
    /// Everyday tech words a general dictionary lacks ("backend", "refactored"), in every form wanted. Skill names
    /// ("Kubernetes", "PostgreSQL") are recognised by <see cref="SkillNeeds.Named"/> instead.
    /// </summary>
    private static readonly HashSet<string> TechWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "api", "apis", "app", "apps", "async", "auth", "backend", "backends", "backlog", "backlogs", "blockchain", "bootcamp",
        "chatbot", "chatbots", "checkout", "codebase", "codebases", "config", "configs", "containerised", "containerized",
        "cybersecurity", "dashboard", "dashboards", "dataset", "datasets", "debugger", "deployable", "dev", "devs", "devops",
        "dockerised", "dockerized", "ecommerce", "endpoint", "endpoints", "fintech", "frontend", "frontends", "fullstack",
        "geospatial", "healthtech", "hotfix", "hotfixes", "insurtech", "integrations", "javascript", "lifecycle", "lifecycles",
        "linter", "linting", "localisation", "login", "logins", "lowcode", "metadata", "microservice", "microservices",
        "middleware", "monorepo", "monorepos", "nocode", "offboarding", "onboard", "onboarded", "onboarding", "ops",
        "pipelines", "proptech", "realtime", "refactor", "refactored", "refactoring", "refactors", "regtech", "repo", "repos",
        "roadmap", "roadmaps", "runbook", "runbooks", "runtime", "runtimes", "saas", "scalability", "scalable", "serverless",
        "signup", "standup", "standups", "subdomain", "teammate", "teammates", "templating", "timestamp", "timestamps",
        "toolchain", "toolset", "uptime", "upskill", "upskilled", "upskilling", "usability", "userbase", "webhook",
        "webhooks", "website", "websites", "workflow", "workflows", "wireframe", "wireframes",
    };

    public static CvCheck Check(CvReading cv, DateOnly today)
    {
        var words = Unknown(cv, today);
        const string why = "The National Careers Service says to get someone else to read your CV to double check your spelling and grammar.";
        return new("spelling", CvPart.Readable, CvCheckStatus.Note, "Check these words",
            words.Count == 0
                ? "Every word we checked is in a British English word list."
                : $"Not in our British English word list: {string.Join(", ", words.Take(Shown))}{(words.Count > Shown ? $" and {words.Count - Shown} more" : "")}. They may be right (a list can't know every word), so check each one.",
            why, CvSource.NationalCareersService);
    }

    /// <summary>The words to check, most frequent first, as written (lower case).</summary>
    public static IReadOnlyList<string> Unknown(CvReading cv, DateOnly today)
    {
        var bulletStarts = new HashSet<string>(CvEvidence.Jobs(cv, today).SelectMany(j => j.Bullets).Select(FirstWord), StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in cv.Sections.Where(s => s.Kind != CvSectionKind.Top).SelectMany(s => s.Lines))
        {
            var text = Link().Replace(line, " ");
            foreach (Match m in Word().Matches(text))
            {
                var word = m.Value.Replace('’', '\'');
                if (word.EndsWith("'s", StringComparison.OrdinalIgnoreCase)) word = word[..^2];
                if (word.Length < MinLength || word.All(char.IsUpper)) continue;
                // Capitalised: a name, place or product, unless it's the first word of a bullet ("Recieved", "Managment").
                if (word.Any(char.IsUpper) && !(bulletStarts.Contains(word) && word.Skip(1).All(char.IsLower))) continue;
                var lower = word.ToLowerInvariant();
                if (IsKnown(lower)) continue;
                counts[lower] = counts.GetValueOrDefault(lower) + 1;
            }
        }
        return counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal).Select(c => c.Key).ToList();
    }

    private static bool IsKnown(string lower) =>
        Dictionary.Value.Contains(lower) || TechWords.Contains(lower) || SkillNeeds.Named(lower).Count > 0
        // "re-run", "co-founded": each part of a hyphenated word is checked on its own by the word pattern, so only
        // a few joined prefixes are left; "reused", "rewritten" are in the list.
        || (lower.StartsWith("re", StringComparison.Ordinal) && lower.Length > 4 && Dictionary.Value.Contains(lower[2..]));

    private static string FirstWord(string bullet) => Word().Match(bullet).Value;

    private static HashSet<string> Load()
    {
        using var stream = typeof(CvSpelling).Assembly.GetManifestResourceStream("RoleRadar.Core.en_GB-ise.txt.gz")
            ?? throw new InvalidOperationException("The British English word list isn't embedded in RoleRadar.Core.");
        using var reader = new StreamReader(new GZipStream(stream, CompressionMode.Decompress));
        var words = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
            if (line.Length > 0) words.Add(line.Replace('’', '\'').ToLowerInvariant());
        return words;
    }

    [GeneratedRegex(@"[A-Za-z]+(?:['’][A-Za-z]+)*")]
    private static partial Regex Word();

    /// <summary>Links and email addresses, removed before words are read.</summary>
    [GeneratedRegex(@"\S+@\S+|\bhttps?://\S+|\bwww\.\S+|\b\S+\.(?:com|co\.uk|org|io|dev|net|uk)\S*", RegexOptions.IgnoreCase)]
    private static partial Regex Link();
}
