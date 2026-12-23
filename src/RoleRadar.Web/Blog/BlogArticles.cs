using Polaris.Cms.Blazor;
using RoleRadar.Core;

namespace RoleRadar.Web;

/// <summary>
/// Every published article in Polaris CMS (#152), newest first, as the crawl files need them. Polaris keeps its answers
/// in memory and falls back to the last one while its server is down; with no answer at all this returns none, so the
/// sitemap and llms.txt still list every page and role.
/// </summary>
public sealed class BlogArticles(PolarisClient polaris, ILogger<BlogArticles> log)
{
    /// <summary>Polaris's largest page.</summary>
    private const int PageSize = 100;

    public async Task<IReadOnlyList<Article>> PublishedAsync()
    {
        var articles = new List<Article>();
        try
        {
            for (var page = 1; ; page++)
            {
                var list = await polaris.GetPostsAsync(page: page, pageSize: PageSize);
                if (list is null) break;
                articles.AddRange(list.Items.Select(ToArticle));
                if (list.Page >= list.TotalPages) break;
            }
        }
        catch (PolarisUnavailableException e)
        {
            log.LogWarning("Articles left out of the crawl files: {Reason}", e.Message);
        }
        return articles;
    }

    /// <summary>The address on this site: Polaris gives a path for posts on a list, a full address elsewhere.</summary>
    internal static Article ToArticle(PostSummary post) =>
        new(Uri.TryCreate(post.Url, UriKind.Absolute, out var full) ? full.AbsolutePath : post.Url, post.Title, post.Excerpt, post.UpdatedAt);
}
