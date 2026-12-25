using System.Text.Json;
using RoleRadar.Core;
using RoleRadar.Web.Api.Contracts;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// Fix prompt round 2, PR 7: the API names a remote role's place "Remote (UK)", as the site does (#164), and keeps the
/// city it was advertised under in <c>advertisedLocation</c>. On 25 Dec 2026 reed-57709678 ("Software QA Tester - Fully
/// Remote") came back as "Halton", reed-57612576 ("... | Remote") as "Birmingham" and reed-57685854 ("... Remote") as
/// "London".
/// </summary>
public class RoleLocationTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("Software QA Tester - Fully Remote", "Halton")]
    [InlineData("Data Migration Engineer - SQL, ETL & Legacy Systems | Remote", "Birmingham")]
    [InlineData("QA Engineer - Fintech SaaS Game Changer. Remote", "London")]
    public void A_remote_role_is_remote_uk_and_keeps_its_advertised_city(string title, string city)
    {
        var summary = RoleSummary.From(Role(Listing(title: title, location: city)));

        Assert.Equal("Remote", summary.WorkMode);
        Assert.Equal(RoleLocation.RemoteUk, summary.Location);
        Assert.Equal(city, summary.AdvertisedLocation);
    }

    [Fact]
    public void An_office_or_hybrid_role_keeps_its_place_in_both()
    {
        var summary = RoleSummary.From(Role(Listing(title: ".NET Developer - Hybrid", location: "Leeds")));

        Assert.Equal(("Leeds", "Leeds"), (summary.Location, summary.AdvertisedLocation));
    }

    [Fact]
    public void The_json_carries_both_fields()
    {
        var json = JsonDocument.Parse(JsonSerializer.Serialize(RoleSummary.From(Role(Listing(title: "Fully Remote C# Developer", location: "Halton"))), Web)).RootElement;

        Assert.Equal("Remote (UK)", json.GetProperty("location").GetString());
        Assert.Equal("Halton", json.GetProperty("advertisedLocation").GetString());
    }

    [Fact]
    public void The_site_and_the_api_use_the_same_words()
    {
        var role = Role(Listing(title: "Fully Remote C# Developer", location: "Halton"));

        Assert.Equal(RoleRadar.Web.Components.Shared.UiFormat.Places(role), RoleSummary.From(role).Location);
    }

    [Fact]
    public void The_rss_feed_says_remote_uk_too()
    {
        var role = Role(Listing(title: "Fully Remote C# Developer", location: "Halton"));
        var xml = RssFeed.Build([role], new Uri("https://roleradar.example/"), new RoleQuery(), Now).ToString();

        Assert.Contains("Remote (UK) ·", xml);
        Assert.DoesNotContain("Halton ·", xml);
    }
}
