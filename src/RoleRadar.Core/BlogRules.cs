using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// The site's writing rules, checked for every post by a test so a post that breaks one fails CI (#132). Each problem
/// starts with the rule's tag in brackets. "The keyword" means its words, small words aside, in any order.
/// </summary>
public static partial class BlogRules
{
    public const int ShortestTitle = 20;
    /// <summary>With " · Role Radar" after it, the page title stays within 65 characters.</summary>
    public const int LongestTitle = 52;
    public const int FewestBodyImages = 3;
    public const int MostBodyImages = 5;

    private static readonly HashSet<string> SmallWords =
        ["a", "an", "the", "in", "on", "of", "to", "for", "is", "are", "do", "does", "and", "or", "with", "by", "at", "it",
         "my", "your", "what", "why", "how", "when", "which", "who", "be", "can", "should", "good"];

    /// <param name="posts">Every post's slug and role, to check a support's pillar.</param>
    /// <param name="imageExists">Whether a site path such as /blog/slug/chart.webp is a file in wwwroot.</param>
    public static IReadOnlyList<string> Check(BlogPost post, IReadOnlyCollection<(string Slug, BlogRole Role)> posts, Func<string, bool> imageExists)
    {
        var problems = new List<string>();
        void Add(string rule, string text) => problems.Add($"[{rule}] {post.Slug}: {text}");
        var words = KeywordWords(post.Keyword);
        bool HasKeyword(string text) => words.IsSubsetOf(Words(text));

        if (post.Title.Length is < ShortestTitle or > LongestTitle)
            Add("title", $"the title is {post.Title.Length} characters; keep it {ShortestTitle}–{LongestTitle}");
        if (!HasKeyword(post.Title)) Add("title", $"the title doesn't contain the keyword \"{post.Keyword}\"");
        if (post.Description.Length is < PageDescription.Shortest or > PageDescription.Longest)
            Add("description", $"the description is {post.Description.Length} characters; keep it {PageDescription.Shortest}–{PageDescription.Longest}");
        if (!HasKeyword(post.Description)) Add("description", "the description doesn't contain the keyword");
        if (!words.IsSubsetOf(post.Slug.Split('-'))) Add("slug", "the slug doesn't contain the keyword's words");

        var blocks = Blocks(post.Body);
        if (blocks.Any(b => b.StartsWith("# ", StringComparison.Ordinal))) Add("h1", "the body has an H1; the title is the page's only H1");
        if (blocks.FirstOrDefault(b => !b.StartsWith('#') && !b.StartsWith("![", StringComparison.Ordinal)) is not { } first || !HasKeyword(first))
            Add("first paragraph", "the first paragraph doesn't contain the keyword");
        if (!blocks.Any(b => b.StartsWith("## ", StringComparison.Ordinal) && HasKeyword(b)))
            Add("h2", "no H2 contains the keyword");
        if ($"{post.Title}{post.Description}{post.Body}".Contains('\u2014'))
            Add("emdash", "uses an em dash; use a comma, colon or full stop");

        if (post.Role == BlogRole.Support && !posts.Any(p => p.Role == BlogRole.Pillar && p.Slug == post.Pillar))
            Add("pillar", $"a support needs the slug of an existing pillar, not \"{post.Pillar}\"");
        if (post.Role != BlogRole.Support && post.Pillar is not null)
            Add("pillar", "only a support names a pillar");

        CheckImage("image", post.Image, post.ImageAlt, "featured image");
        var images = BodyImage().Matches(post.Body);
        if (images.Count is < FewestBodyImages or > MostBodyImages)
            Add("body images", $"has {images.Count} body images; use {FewestBodyImages}–{MostBodyImages}");
        foreach (Match image in images) CheckImage("alt", image.Groups[2].Value, image.Groups[1].Value, "body image");
        return problems;

        void CheckImage(string rule, string? path, string? alt, string what)
        {
            if (path is null || !path.StartsWith("/blog/", StringComparison.Ordinal) || !(path.EndsWith(".webp") || path.EndsWith(".avif")))
                Add("image", $"the {what} \"{path}\" must be a WebP or AVIF file under /blog/");
            else if (!imageExists(path)) Add("image", $"the {what} {path} is not in wwwroot");
            if (string.IsNullOrWhiteSpace(alt)) Add(rule, $"the {what} {path} has no alt text");
        }
    }

    private static HashSet<string> KeywordWords(string keyword) => Words(keyword).Where(w => !SmallWords.Contains(w)).ToHashSet();

    private static HashSet<string> Words(string text) =>
        WordSplit().Split(text.ToLowerInvariant()).Select(w => w.Trim('.')).Where(w => w.Length > 0).ToHashSet();

    /// <summary>The body's blocks (separated by blank lines), outside code fences, each trimmed.</summary>
    private static List<string> Blocks(string body)
    {
        var blocks = new List<string>();
        var current = new List<string>();
        var inFence = false;
        foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("```", StringComparison.Ordinal)) { inFence = !inFence; continue; }
            if (inFence) continue;
            if (line.Length == 0) { Flush(); continue; }
            current.Add(line);
        }
        Flush();
        return blocks;

        void Flush()
        {
            if (current.Count > 0) blocks.Add(string.Join(' ', current));
            current.Clear();
        }
    }

    [GeneratedRegex(@"[^a-z0-9#+.]+")]
    private static partial Regex WordSplit();

    [GeneratedRegex(@"!\[([^\]]*)\]\(([^)\s]+)(?:\s+""[^""]*"")?\)")]
    private static partial Regex BodyImage();
}
