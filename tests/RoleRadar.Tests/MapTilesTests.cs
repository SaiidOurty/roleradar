using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Web.Map;

namespace RoleRadar.Tests;

/// <summary>
/// F1.4 (#88): the UK map file is served from outside the image (a volume) with range requests; when it is missing or
/// unreadable the map is hidden, a warning is logged, and nothing else on the site changes.
/// </summary>
public sealed class MapTilesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("roleradar-map").FullName;

    private string MapFile(byte[]? content = null)
    {
        var path = Path.Combine(_dir, "uk.pmtiles");
        File.WriteAllBytes(path, content ?? [.. Encoding.ASCII.GetBytes("PMTiles"), 3, .. Enumerable.Range(0, 200).Select(i => (byte)i)]);
        return path;
    }

    private static MapTiles Tiles(string? path, LogRecorder? logs = null) =>
        new(Options.Create(new RoleRadarOptions { MapFile = path }), (logs ?? new LogRecorder()).For<MapTiles>(), TimeProvider.System);

    [Fact]
    public void A_readable_map_file_makes_the_map_available() => Assert.True(Tiles(MapFile()).IsAvailable);

    [Fact]
    public void No_map_file_configured_hides_the_map_with_a_warning()
    {
        var logs = new LogRecorder();

        Assert.False(Tiles(null, logs).IsAvailable);
        Assert.Contains(logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("map view is hidden"));
    }

    [Fact]
    public void A_missing_map_file_hides_the_map_and_the_warning_names_it()
    {
        var logs = new LogRecorder();
        var path = Path.Combine(_dir, "missing.pmtiles");

        Assert.False(Tiles(path, logs).IsAvailable);
        var warning = Assert.Single(logs.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains(path, warning.Message);
    }

    [Fact]
    public void A_file_that_is_not_a_map_archive_hides_the_map() =>
        Assert.False(Tiles(MapFile(Encoding.ASCII.GetBytes("<html>not a map</html>"))).IsAvailable);

    [Fact]
    public void The_warning_is_logged_once_not_on_every_check()
    {
        var logs = new LogRecorder();
        var tiles = Tiles(Path.Combine(_dir, "missing.pmtiles"), logs);

        for (var i = 0; i < 5; i++) _ = tiles.IsAvailable;

        Assert.Single(logs.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task The_map_file_is_served_in_ranges()
    {
        await using var app = await ServeAsync(MapFile());
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        var request = new HttpRequestMessage(HttpMethod.Get, MapTiles.Route);
        request.Headers.Range = new RangeHeaderValue(0, 6);
        var part = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal("PMTiles", await part.Content.ReadAsStringAsync());
        Assert.Equal("bytes 0-6/208", part.Content.Headers.ContentRange!.ToString());

        var middle = new HttpRequestMessage(HttpMethod.Get, MapTiles.Route);
        middle.Headers.Range = new RangeHeaderValue(8, 9);
        Assert.Equal(new byte[] { 0, 1 }, await (await http.SendAsync(middle)).Content.ReadAsByteArrayAsync());

        var whole = await http.GetAsync(MapTiles.Route);
        Assert.Equal(HttpStatusCode.OK, whole.StatusCode);
        Assert.Contains("bytes", whole.Headers.AcceptRanges);

        var beyond = new HttpRequestMessage(HttpMethod.Get, MapTiles.Route);
        beyond.Headers.Range = new RangeHeaderValue(5_000, 6_000);
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, (await http.SendAsync(beyond)).StatusCode);
    }

    [Fact]
    public async Task A_HEAD_request_gives_the_size_and_range_support_without_the_body()
    {
        await using var app = await ServeAsync(MapFile());
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        var head = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, MapTiles.Route));

        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Equal(208, head.Content.Headers.ContentLength);
        Assert.Contains("bytes", head.Headers.AcceptRanges);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Without_the_map_file_its_address_is_not_found()
    {
        await using var app = await ServeAsync(Path.Combine(_dir, "missing.pmtiles"));
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(MapTiles.Route)).StatusCode);
    }

    /// <summary>The real endpoint on a local port: range handling is Kestrel's and ASP.NET's, so it is tested through them.</summary>
    private static async Task<WebApplication> ServeAsync(string path)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(Options.Create(new RoleRadarOptions { MapFile = path }));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<MapTiles>();
        var app = builder.Build();
        app.MapRoleRadarMapTiles();
        await app.StartAsync();
        return app;
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
