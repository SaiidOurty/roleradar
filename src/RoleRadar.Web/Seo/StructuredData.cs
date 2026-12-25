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
                    ["@type"] = "Organization", ["@id"] = url + "#organization", ["name"] = SiteIdentity.Name, ["url"] = url,
                    ["email"] = SiteIdentity.ContactEmail,   // no sameAs: the site has no social profiles, and its code repository isn't the same entity (#190)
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
