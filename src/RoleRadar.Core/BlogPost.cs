using System.Globalization;
using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>Where a post sits in its topic cluster: a pillar links down to its supports, a support links up to its pillar.</summary>
public enum BlogRole { Pillar, Support, Standalone }

/// <summary>
/// A blog post (#132): Markdown with front matter between two "---" lines. It is published once <see cref="Published"/>
/// has passed, so a post can sit in the repo until its date.
/// </summary>
public sealed partial record BlogPost(
    string Slug, string Title, string Description, string Keyword, DateTimeOffset Published, DateTimeOffset? Updated,
    BlogRole Role, string? Pillar, string? Image, string? ImageAlt, string Body)
{
    /// <summary>When the post last changed, for the sitemap and structured data.</summary>
    public DateTimeOffset Modified => Updated ?? Published;

    /// <summary>The post from its file, or why it can't be read. Dates need an explicit offset, so they never depend on the server's zone.</summary>
    public static (BlogPost? Post, string? Error) Parse(string slug, string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines.Length == 0 || lines[0].Trim() != "---") return (null, $"{slug}: front matter must start with ---");
        var end = Array.FindIndex(lines, 1, l => l.Trim() == "---");
        if (end < 0) return (null, $"{slug}: front matter is never closed with ---");

        var fields = lines[1..end]
            .Where(l => l.Contains(':'))
            .Select(l => (Key: l[..l.IndexOf(':')].Trim(), Value: l[(l.IndexOf(':') + 1)..].Trim().Trim('"')))
            .ToDictionary(f => f.Key, f => f.Value, StringComparer.OrdinalIgnoreCase);
        string? Field(string key) => fields.TryGetValue(key, out var v) && v.Length > 0 ? v : null;

        foreach (var required in new[] { "title", "description", "keyword", "published", "role" })
            if (Field(required) is null) return (null, $"{slug}: front matter has no {required}");
        if (ReadDate(Field("published")!) is not { } published) return (null, $"{slug}: published must be a date and time with an offset, e.g. 2027-01-18T09:20:00+00:00");
        DateTimeOffset? updated = null;
        if (Field("updated") is { } u && (updated = ReadDate(u)) is null) return (null, $"{slug}: updated must be a date and time with an offset");
        if (!Enum.TryParse<BlogRole>(Field("role"), ignoreCase: true, out var role) || !Enum.IsDefined(role))
            return (null, $"{slug}: role must be pillar, support or standalone");

        return (new BlogPost(slug, Field("title")!, Field("description")!, Field("keyword")!, published, updated, role,
            Field("pillar"), Field("image"), Field("imageAlt"), string.Join('\n', lines[(end + 1)..])), null);
    }

    private static DateTimeOffset? ReadDate(string value) =>
        HasOffset().IsMatch(value) && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    [GeneratedRegex(@"(Z|[+-]\d\d:\d\d)$")]
    private static partial Regex HasOffset();
}
