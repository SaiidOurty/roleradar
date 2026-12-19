using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Places;

namespace RoleRadar.Tests;

/// <summary>
/// /api/roles and /feed.xml with near= (#39), on the demo adverts with some of their places located: the same roles
/// as the page, nearest first, each with its straight-line distance.
/// </summary>
public sealed class NearbyRolesEndpointTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-nearby-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync()
    {
        var settings = new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" };
        await using (var first = await RealApp.StartAsync(settings))   // creates the database with the demo adverts
        {
            await using var scope = first.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            var version = scope.ServiceProvider.GetRequiredService<PlaceReferenceData>().Version;
            foreach (var (name, lat, lon) in new[] { ("Peterborough", 52.5695, -0.2405), ("London", 51.5155, -0.0922), ("Manchester", 53.4808, -2.2426) })
            {
                db.PlaceLocations.RemoveRange(db.PlaceLocations.Where(p => p.Key == PlaceLocator.Key(name)));
                db.PlaceLocations.Add(new PlaceLocationRecord { Key = PlaceLocator.Key(name), Name = name, Latitude = lat, Longitude = lon, Outcome = PlaceOutcome.Town, Version = version, CheckedAt = DateTimeOffset.UtcNow });
            }
            await db.SaveChangesAsync();
        }
        _app = await RealApp.StartAsync(settings);
    }

    [Fact]
    public async Task Roles_near_a_postcode_district_come_nearest_first_with_their_distance()
    {
        var roles = await RolesAsync("/api/roles?near=PE1&radius=100");

        var located = roles.Where(r => r.GetProperty("distance").ValueKind == JsonValueKind.Object).ToList();
        var places = located.Select(r => r.GetProperty("distance").GetProperty("place").GetString()).ToList();
        Assert.Equal("Peterborough", places[0]);
        Assert.Contains("London", places);
        Assert.DoesNotContain("Manchester", places);   // about 110 miles from PE1
        Assert.Equal(located.Select(Miles).Order(), located.Select(Miles));
        var first = located[0].GetProperty("distance");
        Assert.Equal(("straight-line", "the PE1 area"), (first.GetProperty("kind").GetString(), first.GetProperty("measuredFrom").GetString()));

        // Remote roles follow, without a distance; roles with no located place (Oxford, Nottingham, …) are left out.
        Assert.All(roles.Except(located), r => Assert.Equal("Remote", r.GetProperty("workMode").GetString()));
        Assert.DoesNotContain(located, r => r.GetProperty("workMode").GetString() == "Remote");   // remote roles show no distance (#67)
        Assert.NotEmpty(roles.Except(located));
        Assert.DoesNotContain(roles, r => r.GetProperty("location").GetString() == "Oxford");
        Assert.Contains(await RolesAsync("/api/roles?near=PE1&radius=100&unlocated=true"), r => r.GetProperty("location").GetString() == "Oxford");
        Assert.DoesNotContain(await RolesAsync("/api/roles?near=PE1&radius=100&remote=false"), r => r.GetProperty("workMode").GetString() == "Remote");

        static double Miles(JsonElement r) => r.GetProperty("distance").GetProperty("miles").GetDouble();
    }

    [Fact]
    public async Task The_feed_takes_the_same_location_and_says_so()
    {
        var feed = XDocument.Parse(await _app.Http.GetStringAsync("/feed.xml?near=PE1&radius=5"));

        Assert.Contains("within 5 miles of the PE1 area", feed.Root!.Element("channel")!.Element("title")!.Value);
        var descriptions = feed.Descendants("item").Select(i => i.Element("description")!.Value).ToList();
        Assert.Contains(descriptions, d => d.StartsWith("Peterborough · ", StringComparison.Ordinal) && d.Contains("away in a straight line"));
        Assert.DoesNotContain(descriptions, d => d.StartsWith("London", StringComparison.Ordinal));
        Assert.Contains("feed.xml?category=all&amp;near=PE1&amp;radius=5", feed.ToString());   // the self link carries the district only, and states the category (#100)
    }

    [Fact]
    public async Task The_role_list_takes_a_place_from_a_link_and_shows_distances()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/?near=PE1"));

        Assert.Contains("Using the PE1 area", page);
        Assert.Contains("straight-line distances", page);
        Assert.Matches(@"(about \d+ miles?|under 1 mile) · Peterborough", page);
        Assert.Contains("<option value=\"nearest\"", page);
        Assert.Matches(@"\d+ roles? without a precise location", page);
        Assert.Matches(@"feed\.xml\?[^""]*near=PE1&radius=25", page);   // the RSS link for this search
    }

    [Fact]
    public async Task A_link_with_a_full_postcode_is_replaced_by_its_districts()
    {
        using var response = await _app.Http.GetAsync("/?near=PE1%201AA");
        var page = await response.Content.ReadAsStringAsync();

        Assert.Equal("?near=PE1", response.RequestMessage!.RequestUri!.Query);   // redirected
        Assert.Contains("Using the PE1 area", page);
        // The postcode in any form it could be written; not just "1AA", which a random token in the page can contain.
        var decoded = WebUtility.HtmlDecode(page);
        foreach (var form in new[] { "PE1 1AA", "PE11AA", "PE1%201AA", "PE1+1AA" })
            Assert.DoesNotContain(form, decoded, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/api/roles?near=PE1%201AA", HttpStatusCode.BadRequest, "send PE1, not a full postcode")]
    [InlineData("/feed.xml?near=PE1%201AA", HttpStatusCode.BadRequest, "send PE1, not a full postcode")]
    [InlineData("/api/roles?near=ZZ9", HttpStatusCode.BadRequest, "couldn't find the ZZ9 area")]
    [InlineData("/api/roles?near=Gloucestershire", HttpStatusCode.BadRequest, "too large an area")]
    public async Task A_place_that_cant_be_used_is_a_400_that_says_why(string url, HttpStatusCode status, string says)
    {
        using var response = await _app.Http.GetAsync(url);

        Assert.Equal(status, response.StatusCode);
        Assert.Contains(says, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task When_the_place_search_cant_be_reached_the_answer_is_503_with_retry_after()
    {
        using var response = await _app.Http.GetAsync("/api/roles?near=Somewhereton");   // the test app has no network

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(TimeSpan.FromMinutes(1), response.Headers.RetryAfter?.Delta);
        Assert.Contains("unavailable", await response.Content.ReadAsStringAsync());
    }

    private async Task<List<JsonElement>> RolesAsync(string url)
    {
        using var response = await _app.Http.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{url}: {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.EnumerateArray().ToList();
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
