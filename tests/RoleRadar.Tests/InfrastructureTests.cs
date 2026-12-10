using System.Text.Json;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ai;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Demo;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Sources;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class SourceParsingTests
{
    [Fact]
    public void Reed_results_are_mapped_and_cleaned()
    {
        const string json = """
        { "results": [ {
            "jobId": 55512345, "employerName": "Bluefin Recruitment", "jobTitle": "Senior C# Developer",
            "locationName": "London", "minimumSalary": 60000.0, "maximumSalary": 70000.0,
            "expirationDate": "21/01/2027", "date": "08/12/2026",
            "jobDescription": "<p>Build <strong>ASP.NET Core</strong> APIs &amp; Blazor apps.</p>",
            "jobUrl": "https://www.reed.co.uk/jobs/senior-c-developer/55512345" } ] }
        """;

        var listing = Assert.Single(ReedJobSource.Parse(JsonDocument.Parse(json).RootElement, PosterType.Agency));

        Assert.Equal(JobSource.Reed, listing.Source);
        Assert.Equal("55512345", listing.ExternalId);
        Assert.Equal(PosterType.Agency, listing.PosterType);
        Assert.Equal(60_000, listing.SalaryMin);
        Assert.Equal("Build ASP.NET Core APIs & Blazor apps.", listing.Description);
        Assert.Equal(new DateTimeOffset(2027, 1, 21, 0, 0, 0, TimeSpan.Zero), listing.ExpiresAt);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero), listing.PostedAt);
    }

    [Fact]
    public void Reed_hidden_salary_is_null_not_zero()
    {
        const string json = """{ "results": [ { "jobId": 1, "jobTitle": "Dev", "minimumSalary": null, "maximumSalary": 0 } ] }""";
        var listing = Assert.Single(ReedJobSource.Parse(JsonDocument.Parse(json).RootElement, PosterType.DirectEmployer));
        Assert.Null(listing.SalaryMin);
        Assert.Null(listing.SalaryMax);
        Assert.False(listing.HasDisclosedSalary);
    }

    [Fact]
    public void Adzuna_results_are_mapped_with_predicted_salary_and_agency_heuristic()
    {
        const string json = """
        { "results": [ {
            "id": "4981234567", "title": "<strong>.NET</strong> Developer",
            "company": { "display_name": "Northwind Talent Ltd" },
            "location": { "display_name": "Cambridge, Cambridgeshire" },
            "salary_min": 45000, "salary_max": 45000, "salary_is_predicted": "1",
            "created": "2026-12-01T09:30:00Z", "redirect_url": "https://www.adzuna.co.uk/jobs/land/ad/4981234567",
            "description": "Blazor and SQL Server role&hellip;" } ] }
        """;

        var listing = Assert.Single(AdzunaJobSource.Parse(JsonDocument.Parse(json).RootElement));

        Assert.Equal(".NET Developer", listing.Title);
        Assert.Equal(PosterType.Agency, listing.PosterType);
        Assert.True(listing.SalaryIsPredicted);
        Assert.False(listing.HasDisclosedSalary);
        Assert.Equal("Blazor and SQL Server role…", listing.Description);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 9, 30, 0, TimeSpan.Zero), listing.PostedAt);
    }

    [Fact]
    public void Postcodes_io_bulk_response_maps_postcodes_to_towns()
    {
        const string json = """
        { "status": 200, "result": [
            { "query": "M160TT", "result": { "postcode": "M16 0TT", "admin_district": "Trafford", "region": "North West" } },
            { "query": "EC3R8EE", "result": { "postcode": "EC3R 8EE", "admin_district": "City of London" } },
            { "query": "HU12AA", "result": { "postcode": "HU1 2AA", "admin_district": "Kingston upon Hull, City of" } },
            { "query": "ZZ99 9ZZ", "result": null } ] }
        """;

        var towns = PostcodeTowns.Parse(JsonDocument.Parse(json).RootElement).ToDictionary();

        Assert.Equal(3, towns.Count);
        Assert.Equal("Kingston upon Hull", towns["HU1 2AA"]);
        Assert.Equal("Trafford", towns["M16 0TT"]);
        Assert.Equal("City of London", towns["EC3R 8EE"]);
    }

    [Theory]
    [InlineData("https://www.reed.co.uk/jobs/dev/1", "https://www.reed.co.uk/jobs/dev/1")]
    [InlineData("http://www.adzuna.co.uk/jobs/land/ad/1", "http://www.adzuna.co.uk/jobs/land/ad/1")]
    [InlineData("javascript:alert(1)", "")]
    [InlineData("data:text/html,<script>alert(1)</script>", "")]
    [InlineData("/jobs/relative", "")]
    [InlineData(null, "")]
    public void Only_http_links_from_job_boards_are_kept(string? input, string expected) =>
        Assert.Equal(expected, SourceText.SafeUrl(input));

    [Fact]
    public void A_malicious_job_url_from_the_api_is_dropped()
    {
        const string json = """{ "results": [ { "jobId": 9, "jobTitle": "Dev", "jobUrl": "javascript:alert(document.cookie)" } ] }""";
        Assert.Equal("", ReedJobSource.Parse(JsonDocument.Parse(json).RootElement, PosterType.Agency).Single().Url);
    }

    [Fact]
    public void Postcodes_io_outcode_response_gives_the_district()
    {
        var doc = JsonDocument.Parse("""{ "status": 200, "result": { "outcode": "MK9", "admin_district": ["Milton Keynes"] } }""");
        Assert.Equal("Milton Keynes", PostcodeTowns.ParseOutcode(doc.RootElement));
        Assert.Null(PostcodeTowns.ParseOutcode(JsonDocument.Parse("""{ "status": 404, "error": "Outcode not found" }""").RootElement));
    }

    [Fact]
    public void Missing_results_array_yields_nothing() =>
        Assert.Empty(AdzunaJobSource.Parse(JsonDocument.Parse("""{"exception":"AUTH_FAIL"}""").RootElement));
}

public sealed class ListingStoreTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly RoleRadarDbContext _db;

    public ListingStoreTests()
    {
        _connection.Open();
        _db = new RoleRadarDbContext(new DbContextOptionsBuilder<RoleRadarDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
    }

    [Fact]
    public async Task New_listings_are_added_and_repeat_sightings_extend_history()
    {
        var store = new ListingStore(_db);
        var firstPoll = Now.AddHours(-12);

        var first = await store.UpsertAsync([Listing(externalId: "A"), Listing(externalId: "B")], firstPoll);
        var second = await store.UpsertAsync([Listing(externalId: "A", min: 65_000), Listing(externalId: "C")], Now);

        Assert.Equal(new UpsertResult(2, 0), first);
        Assert.Equal(new UpsertResult(1, 1), second);

        var a = await _db.Listings.SingleAsync(l => l.ExternalId == "A");
        Assert.Equal(firstPoll, a.FirstSeenAt);
        Assert.Equal(Now, a.LastSeenAt);
        Assert.Equal(2, a.TimesSeen);
        Assert.Equal(65_000, a.SalaryMin);
        Assert.Equal(3, await _db.Listings.CountAsync());
    }

    [Fact]
    public async Task Purge_deletes_only_job_board_listings_not_seen_since_the_cutoff()
    {
        var store = new ListingStore(_db);
        await store.UpsertAsync([Listing(externalId: "OLD")], Now.AddDays(-130));
        await store.UpsertAsync([Listing(externalId: "RECENT")], Now.AddDays(-5));
        _db.Listings.Add(new JobListing { Source = JobSource.Demo, ExternalId = "DEMO", Title = "Demo", FirstSeenAt = Now.AddDays(-200), LastSeenAt = Now.AddDays(-200) });
        await _db.SaveChangesAsync();

        var deleted = await store.PurgeNotSeenSinceAsync(Now.AddDays(-120));

        Assert.Equal(1, deleted);
        Assert.Equal(["DEMO", "RECENT"], await _db.Listings.Select(l => l.ExternalId).OrderBy(x => x).ToListAsync());
    }

    [Fact]
    public async Task Duplicates_within_one_poll_are_stored_once()
    {
        var result = await new ListingStore(_db).UpsertAsync([Listing(externalId: "X"), Listing(externalId: "X")], Now);
        Assert.Equal(1, result.Added);
    }

    [Fact]
    public async Task Demo_dataset_round_trips_through_the_database_and_exercises_every_signal()
    {
        _db.Listings.AddRange(DemoData.Generate(Now));
        await _db.SaveChangesAsync();
        var listings = await _db.Listings.AsNoTracking().ToListAsync();

        var snapshot = MarketAnalyzer.Analyze(listings, Now);

        Assert.Contains(snapshot.Roles, r => r.Cluster.AgencyPosterCount >= 3 && r.Cluster.HasDirectEmployer);
        Assert.Contains(snapshot.Roles, r => r.Cluster.RepostCount >= 3);
        Assert.Contains(snapshot.Roles, r => r.Signal.Flags.Any(f => f.Code.StartsWith("scam.")));
        Assert.Contains(snapshot.Roles, r => r.Cluster.DisclosedSalary is null && r.EstimatedSalary is not null);
        Assert.All(listings, l => Assert.Equal(JobSource.Demo, l.Source));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}

public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

public sealed class RoleEnricherLimitTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly RoleRadarDbContext _db;

    public RoleEnricherLimitTests()
    {
        _connection.Open();
        _db = new RoleRadarDbContext(new DbContextOptionsBuilder<RoleRadarDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
    }

    private RoleEnricher Enricher() => new(_db,
        Options.Create(new ClaudeOptions { ApiKey = "test-key-not-used", DailyLimit = 5, HourlyLimit = 2 }),
        new FixedClock(Now), NullLogger<RoleEnricher>.Instance);

    private async Task SeedInsightsAsync(params double[] hoursAgo)
    {
        foreach (var h in hoursAgo)
            _db.RoleInsights.Add(new RoleInsight { ClusterKey = Guid.NewGuid().ToString("N"), GeneratedAt = Now.AddHours(-h) });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Under_both_limits_is_allowed()
    {
        await SeedInsightsAsync(0.5, 3);
        Assert.Null(await Enricher().LimitReachedAsync());
    }

    [Fact]
    public async Task Hourly_limit_blocks_a_burst()
    {
        await SeedInsightsAsync(0.1, 0.5);
        Assert.Contains("in a little while", await Enricher().LimitReachedAsync());
    }

    [Fact]
    public async Task Daily_limit_blocks_until_tomorrow_and_yesterday_does_not_count()
    {
        // Now is 09:00 UTC, so 2h-8h ago is today and 10h+ ago is yesterday.
        await SeedInsightsAsync(2, 3, 4, 5, 8, 10, 20, 30);
        Assert.Contains("tomorrow", await Enricher().LimitReachedAsync());
    }

    [Fact]
    public async Task A_limited_request_returns_a_message_without_calling_claude()
    {
        await SeedInsightsAsync(0.1, 0.2);
        var cluster = DuplicateClusterer.Cluster([Listing()]).Single();

        var result = await Enricher().EnrichAsync(cluster);

        Assert.Equal(EnrichmentStatus.Limited, result.Status);
        Assert.Null(result.Insight);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}

public class RoleEnricherTests
{
    private static RoleEnricher Enricher() => new(
        null!, Options.Create(new ClaudeOptions()), TimeProvider.System, NullLogger<RoleEnricher>.Instance);

    [Fact]
    public void Prompt_wraps_untrusted_advert_text_and_dedupes_copies()
    {
        var cluster = DuplicateClusterer.Cluster([
            Listing(company: "Acme Recruitment", min: null, max: null),
            Listing(company: "Acme Recruitment", min: null, max: null),
            Listing(company: "Bright Talent"),
        ]).Single();

        var prompt = RoleEnricher.BuildPrompt(cluster);

        Assert.Contains("<adverts>", prompt);
        Assert.Equal(2, prompt.Split("<advert>").Length - 1);
        Assert.Contains("salary: not stated", prompt);
    }

    [Fact]
    public void Structured_output_is_mapped_to_an_insight()
    {
        const string json = """
        { "likely_end_client": "A UK retail bank (not named)", "sector": "Financial services",
          "tech_stack": ["C#", "ASP.NET Core", "Azure"], "seniority": "senior",
          "summary": "Payments platform modernisation.", "concerns": ["Salary hidden", "Agency only"] }
        """;

        var insight = Enricher().ToInsight("reed-1", json, "claude-opus-5-5");

        Assert.Equal("reed-1", insight.ClusterKey);
        Assert.Equal("C#, ASP.NET Core, Azure", insight.TechStack);
        Assert.Equal("Salary hidden\nAgency only", insight.Concerns);
        Assert.Equal("claude-opus-5-5", insight.Model);
    }
}
