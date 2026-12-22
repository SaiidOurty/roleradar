using System.Collections.Concurrent;
using Markdig;
using RoleRadar.Core;

namespace RoleRadar.Web;

/// <summary>
/// The blog's posts (#132): the Markdown files in Blog/Posts, embedded in the build and read once at startup. A post is
/// served once its publish time has passed, by the clock, so posts can be merged ahead of their date.
/// A file that can't be read stops the app starting; the writing-rules test keeps that from reaching a deploy.
/// </summary>
public sealed class BlogLibrary
{
    private const string ResourcePrefix = "blog/";

    /// <summary>Markdown with tables, footnotes and the like; raw HTML is shown as text, never passed through.</summary>
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().DisableHtml().Build();

    private readonly TimeProvider _clock;
    private readonly ConcurrentDictionary<string, string> _html = new(StringComparer.OrdinalIgnoreCase);

    public BlogLibrary(TimeProvider clock) : this(clock, Embedded()) { }

    public BlogLibrary(TimeProvider clock, IEnumerable<(string Slug, string Text)> files)
    {
        _clock = clock;
        All = files.Select(f => BlogPost.Parse(f.Slug, f.Text))
            .Select(r => r.Post ?? throw new InvalidOperationException($"Blog post can't be read: {r.Error}"))
            .ToList();
    }

    /// <summary>Every post, published or scheduled.</summary>
    public IReadOnlyList<BlogPost> All { get; }

    /// <summary>Posts whose time has come, newest first.</summary>
    public IReadOnlyList<BlogPost> Published()
    {
        var now = _clock.GetUtcNow();
        return All.Where(p => p.Published <= now).OrderByDescending(p => p.Published).ToList();
    }

    /// <summary>A published post by its slug (any case); null for none, or one not yet out.</summary>
    public BlogPost? Find(string slug) => Published().FirstOrDefault(p => string.Equals(p.Slug, slug, StringComparison.OrdinalIgnoreCase));

    public string Html(BlogPost post) => _html.GetOrAdd(post.Slug, _ => Markdown.ToHtml(post.Body, Pipeline));

    private static IEnumerable<(string Slug, string Text)> Embedded()
    {
        var assembly = typeof(BlogLibrary).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            yield return (name[ResourcePrefix.Length..^".md".Length], reader.ReadToEnd());
        }
    }
}
