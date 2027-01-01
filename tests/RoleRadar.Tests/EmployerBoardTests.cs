using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Places;
using RoleRadar.Infrastructure.Sources;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 16: adverts read from employers' own Greenhouse boards. Every employer and advert here is made up.</summary>
public class EmployerBoardPlaceTests
{
    private static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase) { "London", "Cardiff", "Manchester", "Cambridge", "Bristol", "Edinburgh" };

    private static string? Uk(string? location) => EmployerBoardPlace.UkPart(location, Known.Contains);

    [Theory]
    [InlineData("London, United Kingdom", "London")]
    [InlineData("London", "London")]
    [InlineData("Remote (UK)", "United Kingdom")]
    [InlineData("Cardiff, London or Remote (UK)", "Cardiff")]
    [InlineData("Barcelona; Cardiff, London or Remote (UK)", "Cardiff")]
    [InlineData("Edinburgh, Scotland, United Kingdom", "Edinburgh")]
    [InlineData("Office Based - London, UK", "London")]
    [InlineData("Home based - EMEA; Office Based - London, UK", "London")]
    [InlineData("Erith, United Kingdom", "Erith")]                  // a town not on the lists, but the UK is named
    [InlineData("Remote, Poland; Remote, United Kingdom", "United Kingdom")]
    [InlineData("Dublin/London", "London")]
    [InlineData("United Kingdom, Remote", "United Kingdom")]
    public void A_location_that_clearly_says_the_uk_gives_its_place(string location, string place) => Assert.Equal(place, Uk(location));

    [Theory]
    [InlineData("Cambridge, MA")]
    [InlineData("London, Ontario")]
    [InlineData("London, Ontario, Canada")]
    [InlineData("Manchester, NH")]
    [InlineData("Home based - EMEA")]
    [InlineData("Remote")]
    [InlineData("Dublin, Ireland")]
    [InlineData("Remote, United States")]
    [InlineData("Barcelona")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_else_is_left_out(string? location) => Assert.Null(Uk(location));

    [Theory]
    [InlineData("London"), InlineData("Manchester"), InlineData("Cambridge"), InlineData("Bristol"), InlineData("Edinburgh"), InlineData("Leeds")]
    public void The_shipped_place_files_know_the_big_cities(string city)
    {
        var places = PlaceReferenceData.Load();
        Assert.True(places.DistrictFor(city) is not null || places.CorrectionFor(city)?.Point is not null, city);
    }

    [Theory]
    [InlineData("Dublin"), InlineData("Barcelona"), InlineData("Toronto")]
    public void And_not_cities_abroad(string city) => Assert.Null(PlaceReferenceData.Load().DistrictFor(city));
}

public class EmployerBoardReconcileTests
{
    private static JobListing Ad(string id, double hoursUnseen = 0, DateTimeOffset? closed = null)
    {
        var l = Listing(source: JobSource.Greenhouse, externalId: id);
        l.LastSeenAt = Now.AddHours(-hoursUnseen);
        l.ClosedAt = closed;
        return l;
    }

    [Fact]
    public void After_a_read_an_advert_the_board_stopped_listing_is_closed_and_one_listed_again_reopens()
    {
        var gone = Ad("b:1");
        var back = Ad("b:2", closed: Now.AddDays(-2));
        var open = Ad("b:3");

        var closed = EmployerBoards.Reconcile([gone, back, open], new HashSet<string> { "b:2", "b:3" }, Now);

        Assert.Equal(1, closed);
        Assert.Equal(Now, gone.ClosedAt);
        Assert.Null(back.ClosedAt);
        Assert.Null(open.ClosedAt);
    }

    [Fact]
    public void A_failed_read_keeps_adverts_open_for_a_day_then_closes_them()
    {
        var recent = Ad("b:1", hoursUnseen: 20);
        var dayOld = Ad("b:2", hoursUnseen: 25);

        var closed = EmployerBoards.Reconcile([recent, dayOld], null, Now);

        Assert.Equal(1, closed);
        Assert.Null(recent.ClosedAt);
        Assert.Equal(Now, dayOld.ClosedAt);
    }

    [Fact]
    public void Only_roles_with_a_job_board_advert_count_in_the_history()
    {
        Assert.False(EmployerBoards.CountsInHistory(new RoleCluster { Key = "k", Listings = [Listing(source: JobSource.Greenhouse)] }));
        Assert.True(EmployerBoards.CountsInHistory(new RoleCluster { Key = "k", Listings = [Listing(source: JobSource.Greenhouse), Listing()] }));
    }
}

public class GreenhouseParseTests
{
    private static readonly EmployerBoard Board = new("Example Bank", JobSource.Greenhouse, "examplebank");

    // Made up, in the shape boards-api.greenhouse.io/v1/boards/{board}/jobs?content=true returns: the advert is HTML
    // written out as text.
    internal const string Answer = """
        {"jobs":[
          {"id":101,"title":"Senior Backend Engineer","location":{"name":"London, United Kingdom"},
           "absolute_url":"https://jobs.example-bank.test/roles/101","first_published":"2026-11-02T09:00:00-05:00",
           "content":"&lt;p&gt;Build our payments platform in Go.&lt;/p&gt;&lt;p&gt;Message us on WhatsApp to apply.&lt;/p&gt;"},
          {"id":102,"title":"Software Engineer","location":{"name":"Cambridge, MA"},"absolute_url":"https://jobs.example-bank.test/roles/102","content":""},
          {"id":103,"title":"Android Engineer","location":{"name":"Remote (UK)"},"absolute_url":"javascript:alert(1)","content":""}
        ],"meta":{"total":3}}
        """;

    [Fact]
    public void Uk_adverts_become_direct_employer_listings_and_every_id_counts_as_listed()
    {
        var listed = new HashSet<string>();
        using var doc = JsonDocument.Parse(Answer);

        var found = GreenhouseJobSource.Parse(doc.RootElement, Board, listed, n => n == "London", Now);

        Assert.Equal(["examplebank:101", "examplebank:102", "examplebank:103"], listed.Order());
        Assert.Equal(["examplebank:101", "examplebank:103"], found.Select(l => l.ExternalId));
        var first = found[0];
        Assert.Equal((JobSource.Greenhouse, "Example Bank", PosterType.DirectEmployer, "London"), (first.Source, first.Company, first.PosterType, first.Location));
        Assert.Equal("https://jobs.example-bank.test/roles/101", first.Url);
        Assert.Equal("Build our payments platform in Go. Message us on WhatsApp to apply.", first.Description);
        Assert.Equal(new DateTimeOffset(2026, 11, 2, 14, 0, 0, TimeSpan.Zero), first.PostedAt);
        Assert.Equal(TimeSpan.Zero, first.PostedAt!.Value.Offset);   // in UTC, which PostgreSQL insists on (#332)
        Assert.Null(first.SalaryMin);   // pay unknown: not read from the text
        Assert.Contains("scam.messaging-app", AdvertText.Codes(first.TextSignals));   // the text was read for signals
        Assert.Equal("United Kingdom", found[1].Location);
        Assert.Equal("", found[1].Url);   // only http(s) links are kept
    }

    [Fact]
    public void An_answer_without_a_jobs_list_is_a_failed_read() =>
        Assert.Throws<JsonException>(() => GreenhouseJobSource.Parse(JsonDocument.Parse("{}").RootElement, Board, new HashSet<string>(), _ => true, Now));

    [Fact]
    public void The_hand_kept_list_has_twenty_greenhouse_boards_each_once()
    {
        var boards = EmployerBoardList.Load();

        Assert.Equal(20, boards.Count);
        Assert.All(boards, b => Assert.Equal(JobSource.Greenhouse, b.System));
        Assert.Equal(boards.Count, boards.Select(b => b.Board).Distinct().Count());
        Assert.Contains(boards, b => b is { Employer: "Monzo", Board: "monzo" });
        Assert.DoesNotContain(boards, b => b.Board is "wise" or "cleo");   // checked and turned away
    }

    [Fact]
    public void Employer_boards_stay_off_until_switched_on()
    {
        GreenhouseJobSource Source(bool on) => new(new HttpClient(), Options.Create(new EmployerBoardOptions { Enabled = on }),
            PlaceReferenceData.Load(), [Board], TimeProvider.System, NullLogger<GreenhouseJobSource>.Instance);

        Assert.False(Source(on: false).IsConfigured);
        Assert.True(Source(on: true).IsConfigured);
    }
}

/// <summary>Ingestion with a stand-in employer board: one read per board, and adverts closed when the board drops them.</summary>
public sealed class EmployerBoardIngestionTests : IDisposable
{
    private readonly TestDb _db = new();

    /// <summary>
    /// #332: a real Greenhouse answer, with its dates in the employer's time zone, stored through a whole fetch. On
    /// PostgreSQL the "-05:00" date used to fail the save, and with it the whole fetch, Reed's adverts included.
    /// </summary>
    [Fact]
    public async Task A_greenhouse_answer_with_a_time_zone_is_stored()
    {
        var source = new FakeBoards((board, _) =>
        {
            using var doc = JsonDocument.Parse(GreenhouseParseTests.Answer);
            var listed = new HashSet<string>();
            return new BoardRead(GreenhouseJobSource.Parse(doc.RootElement, board, listed, n => n == "London", Now), listed);
        });

        var run = await Ingestion(source).RunAsync(CancellationToken.None);

        Assert.Equal((IngestionOutcome.Complete, null), (run.Outcome, run.Error));
        var stored = Stored().Single(l => l.ExternalId == "alpha:101");
        Assert.Equal(new DateTimeOffset(2026, 11, 2, 14, 0, 0, TimeSpan.Zero), stored.PostedAt);
    }

    /// <summary>
    /// #332: when storing the adverts fails, the fetch is still recorded as failed, so /status shows it. Before, the run's own
    /// record failed with the adverts, and fetches stopped appearing at all.
    /// </summary>
    [Fact]
    public async Task A_fetch_whose_adverts_fail_to_save_is_still_recorded_as_failed()
    {
        using var context = _db.NewContext(new FailListingSaves());
        var ingestion = new IngestionService([new FakeBoards((board, _) => Read(Ad($"{board.Board}:1")))],
            new PostcodeTowns(new HttpClient(), new PostcodeCache(), NullLogger<PostcodeTowns>.Instance), new ListingStore(context),
            context, Options.Create(new RoleRadarOptions()), new FixedClock(Now), NullLogger<IngestionService>.Instance);

        var run = await ingestion.RunAsync(CancellationToken.None);

        Assert.Equal(IngestionOutcome.Failed, run.Outcome);
        var recorded = Assert.Single(_db.NewContext().IngestionRuns.ToList());
        Assert.Equal(IngestionOutcome.Failed, recorded.Outcome);
        Assert.Empty(Stored());
    }

    /// <summary>Fails any save that carries adverts, as PostgreSQL did with a date it couldn't write.</summary>
    private sealed class FailListingSaves : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            eventData.Context!.ChangeTracker.Entries<JobListing>().Any()
                ? throw new InvalidOperationException("could not write an advert")
                : base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    [Fact]
    public async Task Each_board_is_read_once_and_its_adverts_stored_as_the_employers()
    {
        var source = new FakeBoards((board, _) => Read(Ad($"{board.Board}:1")));

        var run = await Ingestion(source).RunAsync(CancellationToken.None);

        Assert.Equal(["alpha", "beta"], source.Reads);
        Assert.Equal((2, 0), (run.SearchesSucceeded, run.SearchesFailed));
        Assert.Equal(["alpha:1", "beta:1"], Stored().Select(l => l.ExternalId).Order());
    }

    [Fact]
    public async Task An_advert_the_board_stops_listing_is_closed_and_a_failed_board_keeps_its_adverts_for_a_day()
    {
        var round = 1;
        var source = new FakeBoards((board, _) => board.Board == "beta" && round > 1 ? BoardRead.Failed("503", 0)
            : round == 1 ? Read(Ad($"{board.Board}:1"), Ad($"{board.Board}:2")) : Read(Ad($"{board.Board}:1")));
        await Ingestion(source).RunAsync(CancellationToken.None);

        round = 2;
        var run = await Ingestion(source).RunAsync(CancellationToken.None);

        var stored = Stored().ToDictionary(l => l.ExternalId);
        Assert.Null(stored["alpha:1"].ClosedAt);
        Assert.NotNull(stored["alpha:2"].ClosedAt);   // alpha's read worked and no longer lists it
        Assert.Null(stored["beta:2"].ClosedAt);       // beta failed: kept for now
        Assert.Equal("Greenhouse board 'beta': 503", run.Error);
    }

    private IngestionService Ingestion(params IJobSource[] sources) => new(
        sources, new PostcodeTowns(new HttpClient(), new PostcodeCache(), NullLogger<PostcodeTowns>.Instance), new ListingStore(_db.Context),
        _db.Context, Options.Create(new RoleRadarOptions()), new FixedClock(Now), NullLogger<IngestionService>.Instance);

    private static JobListing Ad(string id) =>
        Listing(title: "Backend Engineer", company: "Example Bank", poster: PosterType.DirectEmployer, source: JobSource.Greenhouse, externalId: id);

    private static BoardRead Read(params JobListing[] ads) => new(ads, ads.Select(a => a.ExternalId).ToHashSet());

    private List<JobListing> Stored() => _db.NewContext().Listings.ToList();

    public void Dispose() => _db.Dispose();

    private sealed class FakeBoards(Func<EmployerBoard, int, BoardRead> answer) : IEmployerBoardSource
    {
        public List<string> Reads { get; } = [];
        public JobSource Source => JobSource.Greenhouse;
        public bool IsConfigured => true;
        public IReadOnlyList<EmployerBoard> Boards { get; } =
            [new("Alpha", JobSource.Greenhouse, "alpha"), new("Beta", JobSource.Greenhouse, "beta")];

        public Task<BoardRead> ReadAsync(EmployerBoard board, CancellationToken ct)
        {
            Reads.Add(board.Board);
            return Task.FromResult(answer(board, Reads.Count));
        }
    }
}
