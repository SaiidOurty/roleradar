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
    public void Reeds_html_keeps_its_headings_and_list_items_so_the_skills_under_each_heading_are_read()
    {
        // #162: the flat text loses which heading a skill sits under; the line layout keeps it.
        var json = JsonSerializer.Serialize(new
        {
            jobId = 7, jobTitle = "Data Analyst",
            jobDescription = "<p>About us: we use Kubernetes.</p><p><strong>You&#39;ll need:</strong></p>" +
                             "<ul><li>SQL &amp; Python</li><li>Power BI</li></ul><p>Desirable:<br/>Azure</p>",
        });
        var details = ReedJobSource.ParseDetails(JsonDocument.Parse(json).RootElement)!;
        var listing = Listing("Data Analyst");

        AdvertText.Apply(listing, details, DateTimeOffset.UtcNow);

        Assert.Equal("About us: we use Kubernetes.\nYou'll need:\n- SQL & Python\n- Power BI\nDesirable:\nAzure", details.Lines);
        Assert.Equal("+Power BI;+Python;+SQL;~Azure", listing.SkillNeeds);
    }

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
    public async Task Stops_after_four_failures_in_a_row_records_why_and_tries_again_next_poll()
    {
        _db.Context.Listings.AddRange(Listing(externalId: "1"), Listing(externalId: "2"));
        await _db.Context.SaveChangesAsync();
        var board = new FakeBoard(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));

        Assert.Equal(0, await Service(board).RunAsync());

        Assert.Equal(AdvertDetailService.MaxFailuresInARow, board.Paths.Count);   // the same advert, retried
        Assert.False(await _db.NewContext().Listings.AnyAsync(l => l.DetailsReadAt != null));
        var run = await _db.NewContext().StepRuns.SingleAsync();
        Assert.Equal((StepRun.Details, 2, 0, 4), (run.Step, run.Due, run.Done, run.Failed));
        Assert.Equal("4 failed calls in a row (last: Reed answered 429); the rest wait for the next poll", run.Stopped);
    }

    [Fact]
    public async Task One_rate_limited_answer_no_longer_ends_the_run()
    {
        // Round 3, PR 01: a single null used to end the whole run, leaving most adverts unread.
        _db.Context.Listings.AddRange(Listing(externalId: "1"), Listing(externalId: "2"));
        await _db.Context.SaveChangesAsync();
        var calls = 0;
        var board = new FakeBoard(_ => ++calls == 1 ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) : Json(Details));

        Assert.Equal(2, await Service(board).RunAsync());

        var run = await _db.NewContext().StepRuns.SingleAsync();
        Assert.Equal((2, 2, 1), (run.Due, run.Done, run.Failed));
        Assert.Null(run.Stopped);
    }

    [Fact]
    public async Task A_dropped_connection_counts_as_a_failure_not_a_crash()
    {
        _db.Context.Listings.Add(Listing(externalId: "1"));
        await _db.Context.SaveChangesAsync();
        var calls = 0;
        var board = new FakeBoard(_ => ++calls == 1 ? throw new HttpRequestException("reset") : Json(Details));

        Assert.Equal(1, await Service(board).RunAsync());
        Assert.Equal(1, (await _db.NewContext().StepRuns.SingleAsync()).Failed);
    }

    [Fact]
    public async Task Unread_adverts_keep_their_share_when_re_reads_pile_up()
    {
        // Round 3, PR 01: re-reads of week-old adverts must not starve ones never read (reed-57567754 was still unread).
        var rereads = Enumerable.Range(1, 10).Select(i =>
        {
            var l = Listing(externalId: $"old{i}", firstSeenDaysAgo: 1);
            l.DetailsReadAt = Now.AddDays(-9);
            l.SkillNeeds = "+SQL";
            return l;
        }).ToList();
        var unread = Listing(externalId: "57567754", firstSeenDaysAgo: 3);
        _db.Context.Listings.AddRange([.. rereads, unread]);
        await _db.Context.SaveChangesAsync();
        var board = new FakeBoard(_ => Json(Details));

        Assert.Equal(4, await Service(board, max: 4).RunAsync());

        Assert.Equal("/api/1.0/jobs/57567754", board.Paths[0]);
        Assert.Equal(4, board.Paths.Count);
    }

    [Fact]
    public async Task A_backlog_of_unread_adverts_is_read_beyond_the_cap()
    {
        _db.Context.Listings.AddRange(Enumerable.Range(1, 5).Select(i => Listing(externalId: $"{i}")));
        await _db.Context.SaveChangesAsync();
        var board = new FakeBoard(_ => Json(Details));

        Assert.Equal(5, await Service(board, max: 2, backfill: 10).RunAsync());
    }

    [Theory]
    [InlineData(1500, 500, 300, 70, 1200, 1410, 90)]   // a backlog: 210 of the cap plus 1,200 extra; re-reads get the other 90
    [InlineData(0, 500, 300, 70, 1200, 0, 300)]        // nothing unread: re-reads use the whole cap
    [InlineData(50, 500, 300, 70, 1200, 50, 250)]      // a few unread: all read, re-reads fill the rest
    [InlineData(1500, 0, 300, 70, 0, 300, 0)]          // no re-reads and no backfill: unread use the whole cap
    [InlineData(1500, 500, 300, 70, 0, 210, 90)]       // no backfill: the 70% share
    public void Splits_each_run_between_unread_adverts_and_re_reads(int unread, int rereads, int cap, int percent, int backfill, int wantUnread, int wantRereads) =>
        Assert.Equal((wantUnread, wantRereads), AdvertDetailService.Split(unread, rereads, cap, percent, backfill));

    [Theory]
    [InlineData(1, null, 15, 15)]
    [InlineData(2, null, 15, 30)]
    [InlineData(3, null, 15, 60)]
    [InlineData(1, 45, 15, 45)]      // Reed asked for longer
    [InlineData(1, 600, 15, 120)]    // but never more than two minutes
    public void Waits_longer_after_each_failure_and_honours_retry_after(int failures, int? retryAfter, int baseSeconds, int wantSeconds) =>
        Assert.Equal(TimeSpan.FromSeconds(wantSeconds),
            AdvertDetailService.RetryPause(failures, retryAfter is { } s ? TimeSpan.FromSeconds(s) : null, baseSeconds));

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

    private AdvertDetailService Service(FakeBoard board, string? key = "test-key", int max = 300, int backfill = 0)
    {
        var options = Options.Create(new ReedOptions { ApiKey = key, MaxDetailsPerRun = max, MaxBackfillPerRun = backfill, DetailsRetryPauseSeconds = 0 });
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
        fresh.SkillNeeds = "";   // read since skills were read (#162): nothing found, so not due
        fresh.Fingerprint = "";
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
        var seen = Listing(externalId: "2");   // seen in the latest search, read two days ago (skills too): not due
        seen.DetailsReadAt = Now.AddDays(-2);
        seen.SkillNeeds = "";
        seen.Fingerprint = "";
        var stale = Listing(externalId: "3");
        stale.DetailsReadAt = Now.AddDays(-9);
        var closed = Listing(externalId: "4");   // already closed: never read again, even with no skills reading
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

    [Fact]
    public void A_bold_heading_that_runs_straight_into_its_text_gets_its_own_line()
    {
        var json = JsonSerializer.Serialize(new
        {
            jobId = 8, jobTitle = "Developer",
            jobDescription = "<p>Intro.</p><strong>Skills &amp; Experience</strong>We need one of:<ul><li>Kotlin</li></ul>" +
                             "<p><strong>Nice to have:</strong> Rust</p><p>Strong <strong>Go</strong> skills</p>",
        });

        var lines = ReedJobSource.ParseDetails(JsonDocument.Parse(json).RootElement)!.Lines;

        Assert.Equal("Intro.\nSkills & Experience\nWe need one of:\n- Kotlin\nNice to have:\nRust\nStrong Go skills", lines);
    }

    [Fact]
    public async Task An_advert_read_before_skills_were_read_is_due_again_inside_the_refresh_period()
    {
        // #162: adverts read before this change have no skills reading, so they are re-read (oldest first) rather than
        // waiting up to a week; one read since, even with nothing found (""), waits as before.
        var before = Listing(externalId: "1");
        before.DetailsReadAt = Now.AddDays(-2);
        var since = Listing(externalId: "2");
        since.DetailsReadAt = Now.AddDays(-2);
        since.SkillNeeds = "";
        since.Fingerprint = "";
        _db.Context.Listings.AddRange(before, since);
        await _db.Context.SaveChangesAsync();
        var paths = new List<string>();
        var board = new Board(r =>
        {
            paths.Add(r.RequestUri!.AbsolutePath);
            return new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("""{"jobId":1,"jobTitle":"Dev","jobDescription":"<p>Essential:</p><ul><li>Python</li></ul>"}""") };
        });

        Assert.Equal(1, await Service(board).RunAsync());

        Assert.Equal(["/api/1.0/jobs/1"], paths);
        Assert.Equal("+Python", (await _db.NewContext().Listings.SingleAsync(l => l.ExternalId == "1")).SkillNeeds);
    }

    [Fact]
    public async Task An_advert_read_before_fingerprints_is_due_again_inside_the_refresh_period()
    {
        // #215: adverts read before fingerprints have none, so they are read again to get one (the text isn't kept, so
        // there is nothing to fingerprint without reading it); one fingerprinted since, even "" (too short), waits.
        var before = Listing(externalId: "1");
        before.DetailsReadAt = Now.AddDays(-2);
        before.SkillNeeds = "";
        var since = Listing(externalId: "2");
        since.DetailsReadAt = Now.AddDays(-2);
        since.SkillNeeds = "";
        since.Fingerprint = "";
        _db.Context.Listings.AddRange(before, since);
        await _db.Context.SaveChangesAsync();
        var paths = new List<string>();
        var board = new Board(r =>
        {
            paths.Add(r.RequestUri!.AbsolutePath);
            return new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("""{"jobId":1,"jobTitle":"Dev","jobDescription":"<p>Short advert.</p>"}""") };
        });

        Assert.Equal(1, await Service(board).RunAsync());

        Assert.Equal(["/api/1.0/jobs/1"], paths);
        Assert.Equal("", (await _db.NewContext().Listings.SingleAsync(l => l.ExternalId == "1")).Fingerprint);
    }

    private sealed class Board(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request));
    }

    private AdvertDetailService Service(Board board)
    {
        var options = Options.Create(new ReedOptions { ApiKey = "test-key", DetailsRetryPauseSeconds = 0 });
        var reed = new ReedJobSource(new HttpClient(board), options, NullLogger<ReedJobSource>.Instance);
        return new AdvertDetailService(_db.Context, reed, options, Options.Create(new RoleRadarOptions()), new FixedClock(Now),
            NullLogger<AdvertDetailService>.Instance);
    }
}
