namespace Polaris.Cms.Blazor;

/// <summary>The site as set up in polaris.config.json.</summary>
public sealed record SiteInfo(string Name, string Url, bool TrailingSlash, IReadOnlyList<SiteLanguage> Languages);

/// <summary>A language of the blog. The words for the public pages are in <see cref="Labels"/>.</summary>
public sealed record SiteLanguage(
    string Code, string Name, string Locale, string BlogPath, string CategoryPath, string BlogUrl, string RssUrl,
    IReadOnlyDictionary<string, string> Labels, IReadOnlyList<SiteCategory> Categories)
{
    /// <summary>A word or phrase for the page, for example Label("related").</summary>
    public string Label(string key) => Labels.TryGetValue(key, out var text) ? text : key;
}

public sealed record SiteCategory(string Key, string Label, string Blurb, string Url);

public sealed record CategoryLink(string Key, string Label, string Url);

public sealed record CategoryCount(string Key, string Label, string Url, int Count);

/// <summary>A post on a list or card, without its text.</summary>
public record PostSummary
{
    public required int Id { get; init; }
    public required string Lang { get; init; }
    public required string Slug { get; init; }
    public required string Url { get; init; }
    public required string Title { get; init; }
    public required string Excerpt { get; init; }
    public required CategoryLink Category { get; init; }
    public required IReadOnlyList<string> Tags { get; init; }
    public required string Author { get; init; }
    /// <summary>Address of the featured image, or empty.</summary>
    public required string Image { get; init; }
    public required string ImageAlt { get; init; }
    /// <summary>srcset with smaller copies of the featured image, or empty.</summary>
    public required string ImageSet { get; init; }
    public required int ReadingMinutes { get; init; }
    public required bool IsHighlighted { get; init; }
    public required DateTimeOffset PublishedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }
    /// <summary>The publish date written out in the post's language.</summary>
    public required string DateText { get; init; }
    /// <summary>The date of the last change, or empty when it was within a day of publishing.</summary>
    public required string UpdatedText { get; init; }
}

/// <summary>A whole post, ready to show.</summary>
public sealed record Post : PostSummary
{
    public required int? ImageWidth { get; init; }
    public required int? ImageHeight { get; init; }
    public required string AuthorBio { get; init; }
    /// <summary>The key points for the box at the top.</summary>
    public required IReadOnlyList<string> Summary { get; init; }
    /// <summary>The text as HTML. Raw HTML in the source is dropped by the server.</summary>
    public required string Html { get; init; }
    public required IReadOnlyList<PostHeading> Headings { get; init; }
    /// <summary>True when the post has enough headings for a table of contents.</summary>
    public required bool ShowContents { get; init; }
    public required string MarkdownUrl { get; init; }
    public required IReadOnlyList<PostTranslation> Translations { get; init; }
    public required IReadOnlyList<PostSummary> Related { get; init; }
    public required PostSummary? Older { get; init; }
    public required PostSummary? Newer { get; init; }
    public required SeoData Seo { get; init; }
}

public sealed record PostHeading(string Id, string Text, int Level);

public sealed record PostTranslation(string Lang, string LanguageName, string Title, string Url);

/// <summary>One page of the blog index, a category or a tag.</summary>
public sealed record PostPage(
    IReadOnlyList<PostSummary> Items, int Page, int TotalPages, int Total, string NewerUrl, string OlderUrl,
    string Heading, string Blurb, IReadOnlyList<CategoryCount> Categories, SeoData Seo);

/// <summary>Everything for the page's head element.</summary>
public sealed record SeoData(
    string Title, string Description, string Canonical, string Robots, string Image, string ImageAlt, string Type,
    IReadOnlyList<SeoAlternate> Alternates, string JsonLd);

public sealed record SeoAlternate(string Lang, string Url);

internal sealed record Resolved(int Status, string Location);
