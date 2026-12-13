using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RoleRadar.Infrastructure;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Web.Health;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// The health endpoints over real HTTP. Most tests run a small web server with only the app's own health registration and
/// mapping (<see cref="HealthEndpoints"/>), so they can fix the clock and make the database hang. The first test runs the
/// whole app instead (<see cref="RealApp"/>: Program.cs with its error pages, security headers and every other part of the
/// pipeline), to show the health responses come through it unchanged.
/// </summary>
public sealed class HealthEndpointTests : IDisposable
{
    /// <summary>A database nothing listens on, with a password that must never appear in a response.</summary>
    private const string Unreachable = "Host=127.0.0.1;Port=1;Database=nothing;Username=nobody;Password=not-a-real-secret;Timeout=3";

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-health-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task The_real_app_answers_503_with_the_report_when_data_is_stale()
    {
        // As deployed, with a Reed key so fetching is expected. The worker's first fetch can't reach Reed and is recorded as
        // Failed, whenever it finishes; the last data is 20 hours old either way, so the answer can't depend on timing.
        await using var app = await RealApp.StartAsync(new Dictionary<string, string>
        {
            ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}",
            ["Reed:ApiKey"] = "test-key-never-sent",
        });
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            var finished = DateTimeOffset.UtcNow.AddHours(-20);
            db.IngestionRuns.Add(new IngestionRun { StartedAt = finished.AddMinutes(-15), FinishedAt = finished, Sources = "Reed",
                Outcome = IngestionOutcome.Complete, Fetched = 2800, SearchesSucceeded = 48 });
            await db.SaveChangesAsync();
        }

        var details = await app.Http.GetAsync("/health/details");
        var body = await details.Content.ReadAsStringAsync();
        var live = await app.Http.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, details.StatusCode);
        Assert.Equal("application/json", details.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("{\"status\":\"Unhealthy\"", body);   // the report itself, not the not-found page re-executed over it
        Assert.Equal("nosniff", details.Headers.GetValues("X-Content-Type-Options").Single());   // it went through Program's pipeline
        Assert.Contains("no-store", details.Headers.CacheControl?.ToString());
        var report = await ReportAsync(details);
        Assert.Equal("Healthy", report.Checks[HealthEndpoints.Database].Status);
        Assert.Equal("Unhealthy", report.Checks[HealthEndpoints.Ingestion].Status);
        Assert.StartsWith("No new data for 20 h 0 min; it should arrive every 6 h.", report.Checks[HealthEndpoints.Ingestion].Description);
        foreach (var secret in new[] { "test-key-never-sent", _file, "Data Source", "Exception", "   at " })
            Assert.DoesNotContain(secret, body);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("Healthy", await live.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Liveness_stays_healthy_while_every_check_fails()
    {
        await using var site = await StartAsync(Unreachable, createDatabase: false);

        var live = await site.Http.GetAsync("/health");
        var details = await site.Http.GetAsync("/health/details");

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("Healthy", await live.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, details.StatusCode);
        var report = await ReportAsync(details);
        Assert.Equal("Unhealthy", report.Status);
        Assert.Equal("Unhealthy", report.Checks[HealthEndpoints.Database].Status);
        Assert.Equal("Unhealthy", report.Checks[HealthEndpoints.Ingestion].Status);
    }

    [Fact]
    public async Task Failures_never_expose_connection_details_or_exception_text()
    {
        await using var site = await StartAsync(Unreachable, createDatabase: false);

        var body = await (await site.Http.GetAsync("/health/details")).Content.ReadAsStringAsync();

        foreach (var secret in new[] { "127.0.0.1", "Port=1", "not-a-real-secret", "nobody", "Npgsql", "Exception", "   at " })
            Assert.DoesNotContain(secret, body);
        Assert.Contains("Cannot reach the database.", body);
        Assert.Contains("The check failed or timed out.", body);   // the freshness check couldn't read the runs
    }

    [Fact]
    public async Task Fresh_data_answers_200_with_each_check_explained()
    {
        await using var site = await StartAsync($"Data Source={_file}");
        await site.AddRunsAsync((IngestionOutcome.Complete, 2));

        var response = await site.Http.GetAsync("/health/details");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());   // a monitor must never see a cached answer
        Assert.DoesNotContain("\\u", await response.Content.ReadAsStringAsync());   // readable as it arrives: nothing escaped
        var report = await ReportAsync(response);
        Assert.Equal("Healthy", report.Status);
        Assert.Equal(("Healthy", "Connected."), (report.Checks["database"].Status, report.Checks["database"].Description));
        Assert.Equal(("Healthy", "Last data 2 h 0 min ago."), (report.Checks["ingestion"].Status, report.Checks["ingestion"].Description));
        Assert.Equal("Complete", report.Checks["ingestion"].Data.GetProperty("latestOutcome").GetString());
        Assert.Equal(13, report.Checks["ingestion"].Data.GetProperty("staleAfterHours").GetDouble());
    }

    [Fact]
    public async Task A_partial_latest_fetch_is_degraded_but_still_200()
    {
        await using var site = await StartAsync($"Data Source={_file}");
        await site.AddRunsAsync((IngestionOutcome.Complete, 7), (IngestionOutcome.Partial, 1));

        var response = await site.Http.GetAsync("/health/details");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var report = await ReportAsync(response);
        Assert.Equal("Degraded", report.Status);
        Assert.Equal("Partial", report.Checks["ingestion"].Data.GetProperty("latestOutcome").GetString());
    }

    [Fact]
    public async Task Stale_data_answers_503_even_with_the_database_up()
    {
        await using var site = await StartAsync($"Data Source={_file}");
        await site.AddRunsAsync((IngestionOutcome.Complete, 14));

        var response = await site.Http.GetAsync("/health/details");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var report = await ReportAsync(response);
        Assert.Equal(("Unhealthy", "Healthy", "Unhealthy"),
            (report.Status, report.Checks["database"].Status, report.Checks["ingestion"].Status));
        Assert.Equal(HttpStatusCode.OK, (await site.Http.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task A_database_that_never_answers_is_cut_off_by_the_time_limit()
    {
        // A real hang: a server that accepts connections and never answers, as a frozen database does. Cancelling doesn't
        // stop the driver here (it waits for the server to confirm the cancel), so only the service's own limit can.
        using var frozen = new SilentServer();
        await using var site = await StartAsync(frozen.ConnectionString, createDatabase: false, checkTimeout: TimeSpan.FromSeconds(1));

        for (var request = 1; request <= 3; request++)
        {
            var watch = Stopwatch.StartNew();
            var response = await site.Http.GetAsync("/health/details");

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"request {request} took {watch.Elapsed}");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);   // the report, not a 500 from a context disposed in use
            var report = await ReportAsync(response);
            Assert.All(report.Checks.Values, c => Assert.Equal(("Unhealthy", "The check failed or timed out."), (c.Status, c.Description)));
        }
        // The stuck reads are waited on again, not repeated: one connection per check, however many requests arrive.
        Assert.Equal(2, frozen.Connections);
        Assert.Equal(HttpStatusCode.OK, (await site.Http.GetAsync("/health")).StatusCode);
    }

    /// <summary>The site as Program.cs sets it up (worker off, Reed "configured", the clock fixed at <see cref="Now"/>).</summary>
    private async Task<Site> StartAsync(string connection, bool createDatabase = true, TimeSpan? checkTimeout = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        builder.Services.AddRoleRadar(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:RoleRadar"] = connection,
            ["Reed:ApiKey"] = "test-key-not-used",
        }).Build(), runIngestionWorker: false);
        builder.Services.AddRoleRadarHealthChecks(startedAt: Now.AddHours(-30), checkTimeout);
        var app = builder.Build();
        if (createDatabase) await app.Services.InitialiseRoleRadarAsync();
        app.MapRoleRadarHealthChecks();
        await app.StartAsync();
        return new Site(app, new HttpClient { BaseAddress = new Uri(app.Urls.First()) });
    }

    private static async Task<Report> ReportAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        var checks = root.GetProperty("checks").EnumerateArray().ToDictionary(
            c => c.GetProperty("name").GetString()!,
            c => new Check(c.GetProperty("status").GetString()!, c.GetProperty("description").GetString(), c.GetProperty("data").Clone()));
        return new Report(root.GetProperty("status").GetString()!, checks);
    }

    private sealed record Report(string Status, Dictionary<string, Check> Checks);

    private sealed record Check(string Status, string? Description, JsonElement Data);

    private sealed record Site(WebApplication App, HttpClient Http) : IAsyncDisposable
    {
        /// <summary>Runs in the order given (oldest first), each finished this many hours before now.</summary>
        public async Task AddRunsAsync(params (IngestionOutcome Outcome, int HoursAgo)[] runs)
        {
            using var scope = App.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            foreach (var (outcome, hoursAgo) in runs)
                db.IngestionRuns.Add(new IngestionRun { StartedAt = Now.AddHours(-hoursAgo).AddMinutes(-15), FinishedAt = Now.AddHours(-hoursAgo), Outcome = outcome });
            await db.SaveChangesAsync();
        }

        public async ValueTask DisposeAsync()
        {
            Http.Dispose();
            await App.StopAsync();
            await App.DisposeAsync();
        }
    }

    /// <summary>A database server that has frozen: it accepts connections and never sends a byte. Disposing it drops them.</summary>
    private sealed class SilentServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly ConcurrentQueue<TcpClient> _accepted = new();

        public SilentServer()
        {
            _listener.Start();
            _ = AcceptAsync();
        }

        public int Connections => _accepted.Count;

        /// <summary>A long connect timeout, so only the health check's own limit can end the wait.</summary>
        public string ConnectionString =>
            $"Host=127.0.0.1;Port={((IPEndPoint)_listener.LocalEndpoint).Port};Database=none;Username=none;Password=none;Timeout=60";

        private async Task AcceptAsync()
        {
            try { while (true) _accepted.Enqueue(await _listener.AcceptTcpClientAsync()); }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { }   // stopped
        }

        public void Dispose()
        {
            _listener.Stop();
            foreach (var client in _accepted) client.Dispose();
        }
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
