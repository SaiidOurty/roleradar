using RoleRadar.Core;
using System.Text.Json;

namespace RoleRadar.Web;

/// <summary>
/// Schema.org JSON-LD for every page (#126): who runs the site (Organization) and what it is (WebSite). Role pages carry
/// no JobPosting: Role Radar isn't where anyone applies, and that markup is meant for the hiring page itself.
/// </summary>
public static class StructuredData
{
    /// <summary>A BreadcrumbList for a nested page (#130): each step linked by its absolute address, the current page last and unlinked.</summary>
    public static string BreadcrumbScript(Uri root, IReadOnlyList<Crumb> crumbs) =>
        Script(new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "BreadcrumbList",
            ["itemListElement"] = crumbs.Select((crumb, i) =>
            {
                var item = new Dictionary<string, object> { ["@type"] = "ListItem", ["position"] = i + 1, ["name"] = crumb.Name };
                if (crumb.Path is { } path) item["item"] = SiteAddress.Canonical(root, path);
                return item;
            }).ToList(),
        });

    /// <summary>FAQPage for questions shown on the page (#138).</summary>
    public static string FaqScript(IReadOnlyList<FaqEntry> faq) => Script(new Dictionary<string, object>
    {
        ["@context"] = "https://schema.org",
        ["@type"] = "FAQPage",
        ["mainEntity"] = faq.Select(f => new Dictionary<string, object>
        {
            ["@type"] = "Question",
            ["name"] = f.Question,
            ["acceptedAnswer"] = new Dictionary<string, string> { ["@type"] = "Answer", ["text"] = f.Answer },
        }).ToList(),
    });

    /// <summary>A post's BlogPosting (#132): headline, dates, image and who publishes it.</summary>
    public static string ArticleScript(Uri root, BlogPost post)
    {
        var url = SiteAddress.Canonical(root, $"/blog/{post.Slug}");
        var data = new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "BlogPosting",
            ["headline"] = post.Title,
            ["description"] = post.Description,
            ["datePublished"] = post.Published.ToString("yyyy-MM-dd'T'HH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture),
            ["dateModified"] = post.Modified.ToString("yyyy-MM-dd'T'HH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture),
            ["mainEntityOfPage"] = url,
            ["inLanguage"] = "en-GB",
            ["author"] = new Dictionary<string, string> { ["@type"] = "Organization", ["name"] = "Role Radar", ["url"] = root.AbsoluteUri },
            ["publisher"] = new Dictionary<string, string> { ["@id"] = root.AbsoluteUri + "#organization" },
        };
        if (post.Image is { } image) data["image"] = SiteAddress.Canonical(root, image);
        return Script(data);
    }

    /// <summary>The whole script tag. The serializer escapes &lt;, &gt; and &amp;, so no value can end the tag early.</summary>
    public static string SiteScript(Uri root)
    {
        var url = root.AbsoluteUri;
        var data = new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@graph"] = new object[]
            {
                new Dictionary<string, object>
                {
                    ["@type"] = "Organization", ["@id"] = url + "#organization", ["name"] = "Role Radar", ["url"] = url,
                    ["sameAs"] = new[] { "https://github.com/SaiidOurty/roleradar" },
                },
                new Dictionary<string, object>
                {
                    ["@type"] = "WebSite", ["@id"] = url + "#website", ["name"] = "Role Radar", ["url"] = url,
                    ["description"] = SitePages.Home.Description, ["inLanguage"] = "en-GB",
                    ["publisher"] = new Dictionary<string, string> { ["@id"] = url + "#organization" },
                },
            },
        };
        return Script(data);
    }

    private static string Script(object data) => $"<script type=\"application/ld+json\">{JsonSerializer.Serialize(data)}</script>";
}
