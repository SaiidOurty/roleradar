using System.Text.Json;
using RoleRadar.Core;
using RoleRadar.Web;

using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#130: a role page's breadcrumb trail, as BreadcrumbList structured data mirroring its visible "All … roles" link.</summary>
public class BreadcrumbTests
{
    private static readonly Uri Site = new("https://roleradar.uk/");

    [Fact]
    public void A_role_sits_under_its_category_under_the_roles_page()
    {
        var listing = Listing(title: "Senior Security Engineer");
        var cluster = new RoleCluster { Key = listing.SourceKey, Listings = [listing], Category = "security" };

        var crumbs = Breadcrumbs.ForRole(cluster);

        Assert.Equal([new Crumb("Roles", "/"), new Crumb("Cyber security roles", "/?category=security"), new Crumb("Senior Security Engineer", null)], crumbs);
    }

    [Fact]
    public void The_trail_becomes_a_BreadcrumbList_with_absolute_links_and_the_current_page_last()
    {
        var tag = StructuredData.BreadcrumbScript(Site, [new("Roles", "/"), new("Data roles", "/?category=data"), new("Data Engineer <Leeds> & co", null)]);
        const string open = "<script type=\"application/ld+json\">";
        Assert.StartsWith(open, tag);
        var json = tag[open.Length..^"</script>".Length];
        Assert.DoesNotContain("<", json);   // nothing in a title can close the script tag

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("https://schema.org", root.GetProperty("@context").GetString());
        Assert.Equal("BreadcrumbList", root.GetProperty("@type").GetString());
        var items = root.GetProperty("itemListElement").EnumerateArray().ToList();
        Assert.Equal([1, 2, 3], items.Select(i => i.GetProperty("position").GetInt32()));
        Assert.All(items, i => Assert.Equal("ListItem", i.GetProperty("@type").GetString()));
        Assert.Equal("https://roleradar.uk/", items[0].GetProperty("item").GetString());
        Assert.Equal("https://roleradar.uk/?category=data", items[1].GetProperty("item").GetString());
        Assert.Equal("Data Engineer <Leeds> & co", items[2].GetProperty("name").GetString());
        Assert.False(items[2].TryGetProperty("item", out _));   // the page itself
    }

    [Fact]
    public void The_role_page_passes_its_trail_to_PageMeta() =>
        Assert.Contains("Breadcrumbs=\"@Breadcrumbs.ForRole(c)\"",
            File.ReadAllText(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "Components", "Pages", "Role.razor")));
}
