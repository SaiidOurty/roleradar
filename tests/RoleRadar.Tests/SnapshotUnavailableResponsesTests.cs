using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>
/// When no analysis exists and the last rebuild failed (#48), the API and RSS answer 503 with Retry-After, and pages show
/// "temporarily unavailable" with 503, instead of a generic error (#54). Any other error keeps its 500 and page.
/// </summary>
public sealed class SnapshotUnavailableResponsesTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-unavailable-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task With_no_analysis_after_a_failed_rebuild_the_api_feed_and_pages_answer_503_with_retry_after()
    {
        var settings = new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" };
        await (await RealApp.StartAsync(settings)).DisposeAsync();   // creates the database with the demo adverts
        await BreakOneAdvertAsync();
        await using var app = await RealApp.StartAsync(settings);
        // The warm-up's rebuild fails on the unreadable advert, so there is no analysis and the backoff has started.
        await app.Services.GetServices<IHostedService>().OfType<SnapshotWarmUp>().Single().ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(30));

        // JSON is UTF-8 by definition, so only the text answers name their charset.
        foreach (var (path, says, type, charset) in new[]
                 {
                     ("/api/stats", "temporarily unavailable", "application/problem+json", (string?)null),
                     ("/feed.xml", "temporarily unavailable", "text/plain", "utf-8"),   // #58
                     ("/", "Temporarily unavailable", "text/html", "utf-8"),
                 })
        {
            using var response = await app.Http.GetAsync(path);
            var body = await response.Content.ReadAsStringAsync();

            Assert.True(HttpStatusCode.ServiceUnavailable == response.StatusCode, $"{path}: {(int)response.StatusCode}");
            var retryAfter = response.Headers.RetryAfter?.Delta;
            Assert.True(retryAfter > TimeSpan.Zero && retryAfter <= MarketSnapshotService.RetryFailedAfter, $"{path}: Retry-After {retryAfter}");
            Assert.True(body.Contains(says), $"{path}: {body[..Math.Min(body.Length, 300)]}");
            Assert.Equal((type, charset), (response.Content.Headers.ContentType?.MediaType, response.Content.Headers.ContentType?.CharSet));
            foreach (var secret in new[] { _file, "Data Source", "Exception", "Bogus", "   at " })
                Assert.DoesNotContain(secret, body);
        }
        Assert.Equal(HttpStatusCode.OK, (await app.Http.GetAsync("/health")).StatusCode);   // liveness is unchanged (F17)
    }

    [Fact]
    public async Task Any_other_error_keeps_its_500_and_is_left_to_the_error_page()
    {
        var other = new InvalidOperationException("something else");
        var http = new DefaultHttpContext();
        http.Request.Path = "/api/stats";

        Assert.Equal(500, SnapshotUnavailableHandler.StatusFor(other));
        Assert.Equal(503, SnapshotUnavailableHandler.StatusFor(new SnapshotUnavailableException(DateTimeOffset.UtcNow, other)));
        Assert.False(await new SnapshotUnavailableHandler(TimeProvider.System).TryHandleAsync(http, other, CancellationToken.None));
        Assert.False(http.Response.Headers.ContainsKey("Retry-After"));
    }

    /// <summary>Gives one stored advert a value its column can't hold, so reading the adverts (and so every rebuild) fails.</summary>
    private async Task BreakOneAdvertAsync()
    {
        SqliteConnection.ClearAllPools();
        await using var db = new SqliteConnection($"Data Source={_file}");
        await db.OpenAsync();
        await using var command = db.CreateCommand();
        command.CommandText = "UPDATE listings SET PosterType = 'Bogus' WHERE rowid = (SELECT min(rowid) FROM listings)";
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
        SqliteConnection.ClearAllPools();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
