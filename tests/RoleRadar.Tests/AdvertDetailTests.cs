using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Sources;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class AdvertDetailTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    private const string Details = """
        {"jobId":101,"employerName":"Acme Recruitment","jobTitle":"Senior .NET Developer",
         "salaryType":"Per Day","contractType":"Contract","expirationDate":"31/12/2026",
         "externalUrl":"https://careers.example.test/jobs/1",
         "jobDescription":"<p>Great role. Message me on WhatsApp to arrange an interview.</p>"}
        """;

    [Fact]
    public void Reads_the_details_reed_returns()
    {
        var d = ReedJobSource.ParseDetails(JsonDocument.Parse(Details).RootElement)!;

        Assert.Equal("per day", d.SalaryType);
        Assert.Equal("contract", d.ContractType);
        Assert.Equal(new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero), d.ExpiresAt);
        Assert.Equal("https://careers.example.test/jobs/1", d.ApplyUrl);
        Assert.Contains("WhatsApp", d.FullText);
        Assert.DoesNotContain("<p>", d.FullText);
    }

    [Fact]
    public void Wording_deep_in_a_long_advert_is_read()
    {
        var filler = string.Concat(Enumerable.Repeat("<p>You'll build cloud services in C# with a friendly team.</p>", 40));
        var json = JsonSerializer.Serialize(new { jobId = 7, jobTitle = "Senior .NET Developer",
            jobDescription = filler + "<p>Unfortunately we are unable to offer visa sponsorship.</p>" });

        var details = ReedJobSource.ParseDetails(JsonDocument.Parse(json).RootElement)!;
        var listing = Listing();
        AdvertText.Apply(listing, details, Now);

        Assert.True(details.FullText.Length > 2_000);
        Assert.Contains(VisaChecks.RefusedCode, AdvertText.Codes(listing.TextSignals));
    }

    [Fact]
    public void A_blank_job_has_no_details() =>
        Assert.Null(ReedJobSource.ParseDetails(JsonDocument.Parse("""{"jobId":0,"jobTitle":null,"jobDescription":null}""").RootElement));

    [Fact]
    public void Keeps_the_signals_from_the_full_text_but_not_the_text()
    {
        var listing = Listing();
        AdvertText.Apply(listing, ReedJobSource.ParseDetails(JsonDocument.Parse(Details).RootElement), Now);

        Assert.Equal(Now, listing.DetailsReadAt);
        Assert.Equal("scam.messaging-app", listing.TextSignals);
        Assert.Equal("careers.example.test", listing.ApplyHost);
        Assert.DoesNotContain("WhatsApp", listing.Description);
    }

    [Fact]
    public void Signs_found_only_in_the_full_text_count_in_the_score()
    {
        var listing = Listing(description: "Senior .NET role in Cambridge.");
        var before = SignalScorer.Score(Cluster(listing), Now);
        listing.TextSignals = "scam.messaging-app";
        var after = SignalScorer.Score(Cluster(listing), Now);

        Assert.DoesNotContain(before.Flags, f => f.Code == "scam.messaging-app");
        Assert.Contains(after.Flags, f => f.Code == "scam.messaging-app");
        Assert.True(after.Score < before.Score);
    }

    [Fact]
    public void A_sign_in_both_the_snippet_and_the_full_text_counts_once()
    {
        var listing = Listing(description: "Message me on WhatsApp.");
        listing.TextSignals = "scam.messaging-app";

        Assert.Single(SignalScorer.Score(Cluster(listing), Now).Flags, f => f.Code == "scam.messaging-app");
    }

    [Fact]
    public async Task Reads_live_unread_adverts_newest_first_up_to_the_cap()
    {
        var old = Listing(externalId: "1", firstSeenDaysAgo: 10);
        var newest = Listing(externalId: "2", firstSeenDaysAgo: 1);
        var gone = Listing(externalId: "3", firstSeenDaysAgo: 40);
        gone.LastSeenAt = Now.AddDays(-30);
        _db.Context.Listings.AddRange(old, newest, gone);
        await _db.Context.SaveChangesAsync();
        var board = new FakeBoard(_ => Json(Details));

        Assert.Equal(1, await Service(board, max: 1).RunAsync());
        Assert.Equal(["/api/1.0/jobs/2"], board.Paths);

        Assert.Equal(1, await Service(board).RunAsync());
        Assert.Equal(["/api/1.0/jobs/2", "/api/1.0/jobs/1"], board.Paths);
        Assert.Equal(0, await Service(board).RunAsync());

        var stored = await _db.NewContext().Listings.SingleAsync(l => l.ExternalId == "1");
        Assert.Equal("per day", stored.SalaryType);
        Assert.Equal("scam.messaging-app", stored.TextSignals);
    }

    [Fact]
    public async Task Stops_at_the_first_error_and_tries_again_next_poll()
    {
        _db.Context.Listings.AddRange(Listing(externalId: "1"), Listing(externalId: "2"));
        await _db.Context.SaveChangesAsync();

        Assert.Equal(0, await Service(new FakeBoard(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests))).RunAsync());
        Assert.False(await _db.NewContext().Listings.AnyAsync(l => l.DetailsReadAt != null));
    }

    [Fact]
    public async Task A_job_reed_no_longer_has_is_marked_read()
    {
        _db.Context.Listings.Add(Listing(externalId: "1"));
        await _db.Context.SaveChangesAsync();

        Assert.Equal(1, await Service(new FakeBoard(_ => new HttpResponseMessage(HttpStatusCode.NotFound))).RunAsync());
        var stored = await _db.NewContext().Listings.SingleAsync();
        Assert.NotNull(stored.DetailsReadAt);
        Assert.Null(stored.TextSignals);
    }

    [Fact]
    public async Task Does_nothing_without_a_reed_key()
    {
        _db.Context.Listings.Add(Listing());
        await _db.Context.SaveChangesAsync();
        var board = new FakeBoard(_ => Json(Details));

        Assert.Equal(0, await Service(board, key: null).RunAsync());
        Assert.Empty(board.Paths);
    }

    private sealed class FakeBoard(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private AdvertDetailService Service(FakeBoard board, string? key = "test-key", int max = 300)
    {
        var options = Options.Create(new ReedOptions { ApiKey = key, MaxDetailsPerRun = max });
        var reed = new ReedJobSource(new HttpClient(board), options, NullLogger<ReedJobSource>.Instance);
        return new AdvertDetailService(_db.Context, reed, options, Options.Create(new RoleRadarOptions()), new FixedClock(Now),
            NullLogger<AdvertDetailService>.Instance);
    }
}

public class MigrationTests
{
    /// <summary>
    /// Production applies migrations at startup and refuses to start if the model has changed without one.
    /// CI's container runs on SQLite, so this is the check that a model change came with its migration.
    /// </summary>
    [Fact]
    public void The_migrations_match_the_model()
    {
        using var db = new RoleRadarDbContext(new DbContextOptionsBuilder<RoleRadarDbContext>()
            .UseNpgsql("Host=unused;Database=unused").Options);

        Assert.False(db.Database.HasPendingModelChanges());
    }
}

public class ApplicationCountTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("""{"jobId":1,"jobTitle":"Dev","jobDescription":"Role","applicationCount":42}""", 42)]
    [InlineData("""{"jobId":1,"jobTitle":"Dev","jobDescription":"Role","applicationCount":0}""", null)]
    [InlineData("""{"jobId":1,"jobTitle":"Dev","jobDescription":"Role"}""", null)]
    public void Reads_the_applications_count(string json, int? expected) =>
        Assert.Equal(expected, ReedJobSource.ParseDetails(JsonDocument.Parse(json).RootElement)!.Applications);

    [Fact]
    public void A_role_adds_up_its_adverts_counts_once_each()
    {
        var a = Listing(externalId: "a");
        var b = Listing(externalId: "b", company: "Bluefin Recruitment");
        var c = Listing(externalId: "c", company: "Hays");
        AdvertText.Apply(a, new AdvertDetails(null, null, null, null, "", 30), Now.AddDays(-2));
        AdvertText.Apply(b, new AdvertDetails(null, null, null, null, "", 12), Now);

        var applications = Cluster(a, b, c).Applications;

        Assert.Equal(42, applications?.Total);
        Assert.Equal(Now.AddDays(-2), applications?.AsOf);
        Assert.Null(Cluster(c).Applications);
    }

    [Fact]
    public async Task Unread_adverts_come_first_then_counts_over_a_week_old_are_refreshed()
    {
        var fresh = Listing(externalId: "1");
        fresh.DetailsReadAt = Now.AddDays(-2);
        var stale = Listing(externalId: "2");
        stale.DetailsReadAt = Now.AddDays(-9);
        var unread = Listing(externalId: "3");
        _db.Context.Listings.AddRange(fresh, stale, unread);
        await _db.Context.SaveChangesAsync();
        var paths = new List<string>();
        var board = new Board(r =>
        {
            paths.Add(r.RequestUri!.AbsolutePath);
            return new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("""{"jobId":1,"jobTitle":"Dev","jobDescription":"Role","applicationCount":7}""") };
        });

        Assert.Equal(2, await Service(board).RunAsync());

        Assert.Equal(["/api/1.0/jobs/3", "/api/1.0/jobs/2"], paths);
        var stored = await _db.NewContext().Listings.SingleAsync(l => l.ExternalId == "2");
        Assert.Equal(7, stored.ApplicationCount);
        Assert.Equal(Now, stored.DetailsReadAt);
    }

    [Fact]
    public async Task Adverts_gone_quiet_are_rechecked_first_and_closed_when_reed_has_no_job()
    {
        // #165: missing from searches for over a day and not read since: checked ahead of the weekly refresh.
        var quiet = Listing(externalId: "1");
        quiet.LastSeenAt = Now.AddHours(-30);
        quiet.DetailsReadAt = Now.AddDays(-2);
        var seen = Listing(externalId: "2");   // seen in the latest search, read two days ago: not due
        seen.DetailsReadAt = Now.AddDays(-2);
        var stale = Listing(externalId: "3");
        stale.DetailsReadAt = Now.AddDays(-9);
        var closed = Listing(externalId: "4");   // already closed: never read again
        closed.LastSeenAt = Now.AddHours(-30);
        closed.DetailsReadAt = Now.AddDays(-2);
        closed.ClosedAt = Now.AddDays(-1);
        _db.Context.Listings.AddRange(quiet, seen, stale, closed);
        await _db.Context.SaveChangesAsync();
        var paths = new List<string>();
        var board = new Board(r =>
        {
            paths.Add(r.RequestUri!.AbsolutePath);
            return r.RequestUri.AbsolutePath.EndsWith("/1")
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"jobId":3,"jobTitle":"Dev","jobDescription":"Role"}""") };
        });

        Assert.Equal(2, await Service(board).RunAsync());

        Assert.Equal(["/api/1.0/jobs/1", "/api/1.0/jobs/3"], paths);
        var stored = await _db.NewContext().Listings.ToDictionaryAsync(l => l.ExternalId);
        Assert.Equal(Now, stored["1"].ClosedAt);
        Assert.Null(stored["3"].ClosedAt);
    }

    private sealed class Board(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request));
    }

    private AdvertDetailService Service(Board board)
    {
        var options = Options.Create(new ReedOptions { ApiKey = "test-key" });
        var reed = new ReedJobSource(new HttpClient(board), options, NullLogger<ReedJobSource>.Instance);
        return new AdvertDetailService(_db.Context, reed, options, Options.Create(new RoleRadarOptions()), new FixedClock(Now),
            NullLogger<AdvertDetailService>.Instance);
    }
}
