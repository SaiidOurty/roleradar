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

/// <summary>One failed search costs only itself: everything that arrived is stored, and the run says what failed.</summary>
public sealed class IngestionResilienceTests : IDisposable
{
    private static readonly int AllSearches = Categories.All.Sum(c => c.Searches.Count);
    private readonly TestDb _db = new();

    [Fact]
    public async Task A_complete_run_is_reported_as_complete()
    {
        var run = await Ingestion(new Board(JobSource.Reed, (_, n) => Found(Ad($"r{n}")))).RunAsync(CancellationToken.None);

        Assert.Equal(IngestionOutcome.Complete, run.Outcome);
        Assert.Equal((AllSearches, 0, 0), (run.SearchesSucceeded, run.SearchesFailed, run.Retries));
        Assert.Null(run.Error);
        Assert.Equal(AllSearches, Stored().Count);
    }

    [Fact]
    public async Task A_failed_search_does_not_stop_the_searches_after_it()
    {
        var board = new Board(JobSource.Reed, (_, n) => n == 1 ? Failed("503") : Found(Ad($"r{n}")));

        var run = await Ingestion(board).RunAsync(CancellationToken.None);

        Assert.Equal(AllSearches, board.Queries.Count);
        Assert.Equal(IngestionOutcome.Partial, run.Outcome);
        Assert.Equal((AllSearches - 1, 1), (run.SearchesSucceeded, run.SearchesFailed));
        Assert.Equal(AllSearches - 1, Stored().Count);
        Assert.Equal($"Reed '{board.Queries[0]}': 503", run.Error);
    }

    [Fact]
    public async Task Listings_that_arrived_before_a_search_failed_are_stored()
    {
        // The first search's first page arrived and a later one didn't: its listings are kept alongside everyone else's.
        var board = new Board(JobSource.Reed, (_, n) => n == 1 ? new SearchResult([Ad("early")], 2, "timed out") : Found(Ad($"r{n}")));

        var run = await Ingestion(board).RunAsync(CancellationToken.None);

        Assert.Contains("early", Stored());
        Assert.Equal(AllSearches, Stored().Count);
        Assert.Equal(2, run.Retries);
        Assert.EndsWith("timed out after 2 retries", run.Error);
    }

    [Fact]
    public async Task A_search_that_throws_costs_only_that_search()
    {
        var board = new Board(JobSource.Reed, (_, n) => n == 2 ? throw new InvalidOperationException("bug") : Found(Ad($"r{n}")));

        var run = await Ingestion(board).RunAsync(CancellationToken.None);

        Assert.Equal(IngestionOutcome.Partial, run.Outcome);
        Assert.Equal(AllSearches, board.Queries.Count);
        Assert.Contains("unexpected error", run.Error);
    }

    [Fact]
    public async Task Three_failures_in_a_row_skip_the_rest_of_that_boards_searches()
    {
        var board = new Board(JobSource.Reed, (_, _) => Failed("500"));

        var run = await Ingestion(board).RunAsync(CancellationToken.None);

        Assert.Equal(IngestionService.FailuresInARowBeforeSkipping, board.Queries.Count);
        Assert.Equal(IngestionOutcome.Failed, run.Outcome);
        Assert.Equal((0, AllSearches), (run.SearchesSucceeded, run.SearchesFailed));
        Assert.StartsWith($"Reed: {AllSearches - 3} searches skipped after 3 failed in a row", run.Error);
    }

    [Fact]
    public async Task A_search_that_works_resets_the_count_of_failures_in_a_row()
    {
        // Two failures, one success, two failures...: never three in a row, so nothing is skipped.
        var board = new Board(JobSource.Reed, (_, n) => n % 3 == 0 ? Found(Ad($"r{n}")) : Failed("503"));

        var run = await Ingestion(board).RunAsync(CancellationToken.None);

        Assert.Equal(AllSearches, board.Queries.Count);
        Assert.Equal(AllSearches, run.SearchesSucceeded + run.SearchesFailed);
        Assert.Equal(IngestionOutcome.Partial, run.Outcome);
    }

    [Fact]
    public async Task One_boards_failures_never_stop_another_board()
    {
        var reed = new Board(JobSource.Reed, (_, _) => Failed("503"));
        var other = new Board(JobSource.Adzuna, (_, n) => Found(Ad($"a{n}", JobSource.Adzuna)));

        var run = await Ingestion(reed, other).RunAsync(CancellationToken.None);

        Assert.Equal(3, reed.Queries.Count);
        Assert.Equal(AllSearches, other.Queries.Count);
        Assert.Equal(IngestionOutcome.Partial, run.Outcome);
        Assert.Equal((AllSearches, AllSearches), (run.SearchesSucceeded, run.SearchesFailed));
        Assert.Equal(AllSearches, Stored().Count);
    }

    [Fact]
    public async Task The_same_advert_from_several_searches_and_runs_is_stored_once()
    {
        var board = new Board(JobSource.Reed, (_, n) => n == 1 ? Failed("503") : Found(Ad("same")));

        await Ingestion(board).RunAsync(CancellationToken.None);
        await Ingestion(board).RunAsync(CancellationToken.None);

        var stored = await _db.NewContext().Listings.SingleAsync();
        Assert.Equal(("same", 2), (stored.ExternalId, stored.TimesSeen));
    }

    [Fact]
    public async Task A_run_where_every_search_failed_deletes_nothing()
    {
        await Store(Ad("old", lastSeenDaysAgo: 400), Ad("recent", lastSeenDaysAgo: 1));

        await Ingestion(new Board(JobSource.Reed, (_, _) => Failed("503"))).RunAsync(CancellationToken.None);

        Assert.Equal(["old", "recent"], Stored().Order());
    }

    [Fact]
    public async Task A_partial_run_keeps_adverts_it_did_not_see_and_still_clears_long_gone_ones()
    {
        await Store(Ad("old", lastSeenDaysAgo: 400), Ad("recent", lastSeenDaysAgo: 1));

        await Ingestion(new Board(JobSource.Reed, (_, n) => n == 1 ? Failed("503") : Found(Ad($"r{n}")))).RunAsync(CancellationToken.None);

        Assert.Contains("recent", Stored());
        Assert.DoesNotContain("old", Stored());
    }

    [Fact]
    public async Task A_page_that_fails_keeps_the_pages_before_it_and_the_other_filter_still_runs()
    {
        // Agency adverts arrive; the direct-employer search keeps failing (retried twice, then given up).
        var server = new ReedServer(r => r.RequestUri!.Query.Contains("postedByDirectEmployer")
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : Page(1));

        var result = await Reed(server).SearchAsync(".NET developer", null, CancellationToken.None);

        Assert.Equal(["1"], result.Listings.Select(l => l.ExternalId));
        Assert.Equal(("503", 2), (result.Error, result.Retries));
        Assert.Equal(4, server.Calls);   // one agency page, three direct-employer attempts
    }

    [Fact]
    public async Task A_retried_page_is_counted_once()
    {
        var calls = 0;
        var server = new ReedServer(_ => ++calls == 1 ? new HttpResponseMessage(HttpStatusCode.BadGateway) : Page(7));

        var result = await Reed(server).SearchAsync(".NET developer", null, CancellationToken.None);

        Assert.True(result.Complete);
        Assert.Equal(["7"], result.Listings.Select(l => l.ExternalId).Distinct());
        Assert.Single(result.Listings);
        Assert.Equal(1, result.Retries);
    }

    [Fact]
    public async Task A_rejected_key_is_not_retried_and_neither_key_nor_address_reaches_the_run_record()
    {
        var server = new ReedServer(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var run = await Ingestion(Reed(server)).RunAsync(CancellationToken.None);

        Assert.Equal(IngestionOutcome.Failed, run.Outcome);
        Assert.Equal(3 * 2, server.Calls);   // three searches, one call per filter, no retries
        Assert.Contains("401", run.Error);
        Assert.DoesNotContain("secret-key", run.Error);
        Assert.DoesNotContain("reed.co.uk", run.Error);
    }

    [Fact]
    public void A_long_list_of_problems_is_cut_with_a_count_of_the_rest()
    {
        var problems = Enumerable.Range(1, 40).Select(i => $"Reed 'Search number {i} for a long job title': timed out after 2 retries").ToList();

        var summary = IngestionService.Summary(problems)!;

        Assert.True(summary.Length <= IngestionService.MaxErrorLength, $"{summary.Length} characters");
        Assert.Matches(@"\(\+\d+ more\)$", summary);
        Assert.StartsWith(problems[0], summary);
    }

    private IngestionService Ingestion(params IJobSource[] boards) => new(
        boards, new PostcodeTowns(new HttpClient(), new PostcodeCache(), NullLogger<PostcodeTowns>.Instance), new ListingStore(_db.Context),
        _db.Context, Options.Create(new RoleRadarOptions()), new FixedClock(Now), NullLogger<IngestionService>.Instance);

    private static ReedJobSource Reed(ReedServer server) => new(
        new HttpClient(new RetryHandler(baseDelay: TimeSpan.FromMilliseconds(1)) { InnerHandler = server }),
        Options.Create(new ReedOptions { ApiKey = "secret-key" }), NullLogger<ReedJobSource>.Instance);

    private static JobListing Ad(string id, JobSource source = JobSource.Reed, int lastSeenDaysAgo = 0)
    {
        var listing = Listing(source: source, externalId: id);
        listing.LastSeenAt = Now.AddDays(-lastSeenDaysAgo);
        listing.FirstSeenAt = listing.LastSeenAt.AddDays(-1);
        return listing;
    }

    private async Task Store(params JobListing[] listings)
    {
        _db.Context.Listings.AddRange(listings);
        await _db.Context.SaveChangesAsync();
        _db.Context.ChangeTracker.Clear();
    }

    private List<string> Stored() => _db.NewContext().Listings.Select(l => l.ExternalId).ToList();

    private static SearchResult Found(params JobListing[] listings) => new(listings);

    private static SearchResult Failed(string error) => new([], 0, error);

    private static HttpResponseMessage Page(int jobId) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($$"""{"results":[{"jobId":{{jobId}},"jobTitle":"Senior .NET Developer","employerName":"Acme","locationName":"Cambridge","jobDescription":"C# and Azure"}]}"""),
    };

    public void Dispose() => _db.Dispose();

    /// <summary>A board answering each search from a script, given the search terms and the call's number (from 1).</summary>
    private sealed class Board(JobSource source, Func<string, int, SearchResult> answer) : IJobSource
    {
        public List<string> Queries { get; } = [];
        public JobSource Source => source;
        public bool IsConfigured => true;

        public Task<SearchResult> SearchAsync(string keywords, string? location, CancellationToken ct)
        {
            Queries.Add(keywords);
            return Task.FromResult(answer(keywords, Queries.Count));
        }
    }

    private sealed class ReedServer(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }
}
