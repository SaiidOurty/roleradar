using System.Text.Json;

namespace RoleRadar.Web;

/// <summary>
/// Schema.org JSON-LD for every page (#126): who runs the site (Organization) and what it is (WebSite). Role pages carry
/// no JobPosting: Role Radar isn't where anyone applies, and that markup is meant for the hiring page itself.
/// </summary>
public static class StructuredData
{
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
        return $"<script type=\"application/ld+json\">{JsonSerializer.Serialize(data)}</script>";
    }
}
