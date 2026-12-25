using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RoleRadar.Core;
using RoleRadar.Web.Api.Contracts;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #169: the API gives each role a link to its advert, and /api/roles/{id} lists every advert behind one role with its
/// link, so a client no longer has to fetch each Reed page to find it. Advert text isn't served: Role Radar keeps only
/// what it read from it, and links adverts back to their source rather than republishing them.
/// </summary>
public sealed class RoleLinkApiTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-links-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    private static JobListing Advert(string url, PosterType poster = PosterType.Agency)
    {
        var listing = Listing(poster: poster);
        listing.Url = url;
        return listing;
    }

    [Fact]
    public void A_role_links_to_the_advert_it_is_shown_as()
    {
        // The representative advert (here the employer's own) is the one the role's title and pay come from.
        var role = Role(Cluster(Advert("https://www.reed.co.uk/jobs/1"), Advert("https://www.reed.co.uk/jobs/2", PosterType.DirectEmployer)));

        Assert.Equal("https://www.reed.co.uk/jobs/2", RoleSummary.From(role).Url);
    }

    [Fact]
    public void A_role_whose_main_advert_has_no_link_uses_another_one_and_otherwise_has_none()
    {
        Assert.Equal("https://www.reed.co.uk/jobs/1",
            RoleSummary.From(Role(Cluster(Advert("", PosterType.DirectEmployer), Advert("https://www.reed.co.uk/jobs/1")))).Url);
        Assert.Null(RoleSummary.From(Role(Cluster(Advert("")))).Url);
    }

    [Fact]
    public void One_role_lists_each_advert_with_who_posted_it_and_whether_it_is_closed()
    {
        var open = Advert("https://www.reed.co.uk/jobs/1");
        var closed = Advert("https://www.reed.co.uk/jobs/2");
        closed.Company = "Other Recruitment";
        closed.ClosedAt = Now.AddHours(-1);

        var detail = RoleDetail.From(Role(Cluster(open, closed)), Now);

        Assert.Equal(open.SourceKey, detail.Role.Id);
        Assert.Equal(["Acme Recruitment", "Other Recruitment"], detail.Adverts.Select(a => a.Advertiser));
        Assert.Equal([false, true], detail.Adverts.Select(a => a.Closed));
        Assert.Equal("role,adverts", Fields(detail));
        Assert.Equal("source,advertiser,advertiserType,title,location,url,firstSeen,lastSeen,closed", Fields(detail.Adverts[0]));
    }

    [Fact]
    public async Task The_role_endpoint_returns_one_role_and_its_adverts_and_404_for_an_unknown_id()
    {
        using var list = JsonDocument.Parse(await _app.Http.GetStringAsync("/api/roles"));
        var first = list.RootElement[0];
        Assert.True(first.TryGetProperty("url", out _));   // null in the demo data, which has no real adverts

        using var one = JsonDocument.Parse(await _app.Http.GetStringAsync($"/api/roles/{first.GetProperty("id").GetString()}"));
        Assert.Equal(first.GetProperty("id").GetString(), one.RootElement.GetProperty("role").GetProperty("id").GetString());
        Assert.Equal(first.GetProperty("adverts").GetInt32(), one.RootElement.GetProperty("adverts").GetArrayLength());

        var missing = await _app.Http.GetAsync("/api/roles/reed-0");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task The_api_docs_describe_the_role_endpoint() =>
        Assert.Contains("/api/roles/{id}", WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/api-docs")));

    private static string Fields<T>(T value) =>
        string.Join(',', JsonDocument.Parse(JsonSerializer.Serialize(value, Web)).RootElement.EnumerateObject().Select(p => p.Name));

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
