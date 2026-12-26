using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Sources;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// Fix prompt round 2, PR 4: an advert whose page Reed has taken down closes the same day, even while Reed's search
/// still returns it. On 25 Dec 2026 reed-57623312 (Noir, ".NET Developer") answered 404 on reed.co.uk yet showed as
/// live, last seen that evening; so did 74 of Noir's 86 roles and about 12% of a sample of the rest.
/// </summary>
public class AdvertPageCheckTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    private const string GonePage = "https://www.reed.co.uk/jobs/net-developer/57623312";
    private const string LivePage = "https://www.reed.co.uk/jobs/net-developer/57688443";

    [Theory]
    [InlineData(200, PageCheck.Open)]
    [InlineData(404, PageCheck.Gone)]
    [InlineData(410, PageCheck.Gone)]
    [InlineData(403, PageCheck.NoAnswer)]   // a block says nothing about the advert
    [InlineData(429, PageCheck.NoAnswer)]
    [InlineData(503, PageCheck.NoAnswer)]
    [InlineData(null, PageCheck.NoAnswer)]
    public void Only_a_missing_page_closes_an_advert(int? status, PageCheck expected) =>
        Assert.Equal(expected, AdvertClosure.FromStatus(status));

    [Theory]
    [InlineData(GonePage, true)]
    [InlineData("https://reed.co.uk/jobs/x/1", true)]
    [InlineData("http://www.reed.co.uk/jobs/x/1", false)]
    [InlineData("https://careers.example.test/jobs/1", false)]   // an apply link elsewhere is never checked
    [InlineData("https://www.reed.co.uk/recruiters/acme", false)]
    public void Only_reeds_own_job_pages_are_checked(string url, bool checkedPage) =>
        Assert.Equal(checkedPage, AdvertPageChecker.IsReedJobPage(url));

    private static JobListing Advert(string id, string url, DateTimeOffset? pageCheckedAt = null)
    {
        var listing = Listing(".NET Developer", "Noir", externalId: id);
        listing.Url = url;
        listing.PageCheckedAt = pageCheckedAt;
        return listing;
    }

    [Fact]
    public async Task A_page_reed_has_taken_down_closes_its_advert_and_its_role_is_no_longer_live()
    {
        _db.Context.Listings.AddRange(Advert("57623312", GonePage), Advert("57688443", LivePage));
        await _db.Context.SaveChangesAsync();
        var site = new Site(r => r.RequestUri!.AbsoluteUri == GonePage ? HttpStatusCode.NotFound : HttpStatusCode.OK);

        Assert.Equal(1, await Service(site).RunAsync());

        var stored = await _db.NewContext().Listings.ToDictionaryAsync(l => l.ExternalId);
        Assert.Equal(Now, stored["57623312"].ClosedAt);
        Assert.Null(stored["57688443"].ClosedAt);
        Assert.Equal(Now, stored["57688443"].PageCheckedAt);
        Assert.All(site.Requests, r => Assert.Equal(HttpMethod.Head, r.Method));

        var snapshot = new MarketSnapshot(Now, new MarketStats(2, 2, 0, 1, 0, 0, 0),
            stored.Values.Select(l => Role(Cluster(l))).ToList(), new Dictionary<string, MarketStats>()) { LiveSince = Now.AddDays(-3) };
        Assert.Equal(["57688443"], stored.Values.Where(l => snapshot.IsLive(Cluster(l))).Select(l => l.ExternalId));
    }

    [Fact]
    public async Task A_page_checked_today_waits_until_tomorrow_and_unchecked_pages_come_first()
    {
        _db.Context.Listings.AddRange(
            Advert("1", LivePage, pageCheckedAt: Now.AddHours(-3)),    // checked this morning: not due
            Advert("2", LivePage, pageCheckedAt: Now.AddHours(-30)),   // checked yesterday: due
            Advert("3", LivePage));                                     // never checked: first
        await _db.Context.SaveChangesAsync();
        var site = new Site(_ => HttpStatusCode.OK);

        await Service(site, max: 1).RunAsync();
        await Service(site).RunAsync();

        var stored = await _db.NewContext().Listings.ToDictionaryAsync(l => l.ExternalId);
        Assert.Equal(Now.AddHours(-3), stored["1"].PageCheckedAt);
        Assert.Equal(Now, stored["2"].PageCheckedAt);
        Assert.Equal(Now, stored["3"].PageCheckedAt);
        Assert.Equal(2, site.Requests.Count);
    }

    [Fact]
    public async Task Answers_that_say_nothing_change_nothing_and_a_few_in_a_row_end_the_run()
    {
        _db.Context.Listings.AddRange(Enumerable.Range(1, 6).Select(i => Advert(i.ToString(), LivePage)));
        await _db.Context.SaveChangesAsync();
        var site = new Site(_ => HttpStatusCode.Forbidden);

        Assert.Equal(0, await Service(site).RunAsync());

        Assert.Equal(AdvertPageCheckService.MaxNoAnswersInARow, site.Requests.Count);
        Assert.All(await _db.NewContext().Listings.ToListAsync(), l => Assert.Null(l.PageCheckedAt ?? l.ClosedAt));
        var run = await _db.NewContext().StepRuns.SingleAsync();
        Assert.Equal((StepRun.Pages, 6, 0, 3), (run.Step, run.Due, run.Done, run.Failed));
        Assert.Equal("3 answers in a row said nothing (last: Reed answered 403); the rest wait for the next poll", run.Stopped);
    }

    [Fact]
    public async Task When_reed_asks_us_to_wait_we_wait_and_check_the_same_page_again()
    {
        // Round 3, PR 02: Reed's Cloudflare answered 403/429 after ~100 quick requests; a Retry-After is honoured.
        _db.Context.Listings.Add(Advert("57623304", GonePage));
        await _db.Context.SaveChangesAsync();
        var calls = 0;
        var site = new Site(_ => ++calls == 1 ? HttpStatusCode.TooManyRequests : HttpStatusCode.NotFound, retryAfter: TimeSpan.Zero);

        Assert.Equal(1, await Service(site).RunAsync());

        Assert.Equal(2, site.Requests.Count);
        Assert.Equal(Now, (await _db.NewContext().Listings.SingleAsync()).ClosedAt);
    }

    [Fact]
    public async Task A_wait_longer_than_two_minutes_ends_the_run_instead()
    {
        _db.Context.Listings.AddRange(Advert("1", LivePage), Advert("2", LivePage));
        await _db.Context.SaveChangesAsync();
        var site = new Site(_ => HttpStatusCode.TooManyRequests, retryAfter: TimeSpan.FromMinutes(30));

        Assert.Equal(0, await Service(site).RunAsync());

        Assert.Single(site.Requests);
        Assert.Equal("Reed asked us to wait 30 minutes; the rest wait for the next poll", (await _db.NewContext().StepRuns.SingleAsync()).Stopped);
    }

    [Fact]
    public void The_riskiest_adverts_are_checked_first()
    {
        // Round 3, PR 02: Noir posted 76 ".NET Developer" adverts, 74 of them gone from reed.co.uk.
        var noir = Enumerable.Range(1, 6).Select(i => Advert($"5762330{i}", GonePage)).ToList();   // one advertiser, one title, many copies
        var quiet = Listing("Data Analyst", "Harnham", externalId: "57617575");
        quiet.LastSeenAt = Now.AddHours(-30);
        var old = Listing("QA Engineer", "Acme", externalId: "old", firstSeenDaysAgo: 40);
        var quietOldCopy = Advert("57623251", GonePage);
        quietOldCopy.LastSeenAt = Now.AddHours(-30);
        quietOldCopy.FirstSeenAt = Now.AddDays(-40);
        var ordinary = Listing("Software Developer", "Fabrikam", externalId: "plain");
        var neverChecked = Listing("Tester", "Contoso", externalId: "never");
        ordinary.PageCheckedAt = Now.AddDays(-2);
        List<JobListing> live = [ordinary, neverChecked, quiet, old, .. noir, quietOldCopy];

        var order = AdvertPageCheckService.Order(live, live, Now, Now.AddHours(-24)).Select(l => l.ExternalId).ToList();

        Assert.Equal("57623251", order[0]);                                           // quiet, old and a copy: three risks
        Assert.Equal(["never", "plain"], order[^2..]);                                // no risk: unchecked first
        Assert.True(order.IndexOf("57617575") < order.IndexOf("never"));
        Assert.True(order.IndexOf("old") < order.IndexOf("never"));
        Assert.True(order.IndexOf("57623301") < order.IndexOf("never"));
    }

    [Fact]
    public async Task Checks_can_be_switched_off()
    {
        _db.Context.Listings.Add(Advert("1", GonePage));
        await _db.Context.SaveChangesAsync();
        var site = new Site(_ => HttpStatusCode.NotFound);

        Assert.Equal(0, await Service(site, max: 0).RunAsync());
        Assert.Empty(site.Requests);
    }

    [Fact]
    public async Task A_closed_advert_the_search_still_returns_isnt_seen_again()
    {
        // "Last seen" only moves while the advert is up, so a closed one doesn't look freshly advertised.
        var closed = Advert("57623312", GonePage);
        closed.ClosedAt = Now.AddDays(-1);
        closed.LastSeenAt = Now.AddDays(-1);
        var open = Advert("57688443", LivePage);
        open.LastSeenAt = Now.AddDays(-1);
        _db.Context.Listings.AddRange(closed, open);
        await _db.Context.SaveChangesAsync();

        await new ListingStore(_db.NewContext()).UpsertAsync([Advert("57623312", GonePage), Advert("57688443", LivePage)], Now);

        var stored = await _db.NewContext().Listings.ToDictionaryAsync(l => l.ExternalId);
        Assert.Equal(Now.AddDays(-1), stored["57623312"].LastSeenAt);
        Assert.Equal(Now, stored["57688443"].LastSeenAt);
    }

    private AdvertPageCheckService Service(Site site, int max = 1000) => new(
        _db.Context, new AdvertPageChecker(new HttpClient(site)) { PauseBetweenCalls = TimeSpan.Zero },
        Options.Create(new ReedOptions { MaxPageChecksPerRun = max }), Options.Create(new RoleRadarOptions()), new FixedClock(Now),
        NullLogger<AdvertPageCheckService>.Instance);

    private sealed class Site(Func<HttpRequestMessage, HttpStatusCode> answer, TimeSpan? retryAfter = null) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            var response = new HttpResponseMessage(answer(request));
            if (retryAfter is { } wait && !response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
                response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(wait);
            return Task.FromResult(response);
        }
    }
}
