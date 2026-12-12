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
/// An advert's title, advertiser and place are cut to their columns before saving: PostgreSQL enforces column lengths, so
/// one unusually long value would otherwise fail the save of every advert in the run.
/// </summary>
public sealed class ColumnLengthTests
{
    private const int TitleLimit = 300, AdvertiserLimit = 200, PlaceLimit = 200;

    public static TheoryData<TestDatabase> Databases => Postgres.AndSqlite();

    [Fact]
    public void The_limits_are_the_ones_the_database_has()
    {
        using var db = new TestDb(TestDatabase.Sqlite);
        var listing = db.Context.Model.FindEntityType(typeof(JobListing))!;

        Assert.Equal((TitleLimit, AdvertiserLimit, PlaceLimit),
            (listing.FindProperty(nameof(JobListing.Title))!.GetMaxLength(), listing.FindProperty(nameof(JobListing.Company))!.GetMaxLength(),
             listing.FindProperty(nameof(JobListing.Location))!.GetMaxLength()));
    }

    [Theory, MemberData(nameof(Databases))]
    public async Task Text_exactly_at_the_limit_is_stored_whole(TestDatabase database)
    {
        using var db = new TestDb(database);
        var ad = Listing(title: new string('t', TitleLimit), company: new string('c', AdvertiserLimit), location: new string('p', PlaceLimit));

        await new ListingStore(db.Context).UpsertAsync([ad], Now);

        var stored = await db.NewContext().Listings.SingleAsync();
        Assert.Equal((new string('t', TitleLimit), new string('c', AdvertiserLimit), new string('p', PlaceLimit)), (stored.Title, stored.Company, stored.Location));
    }

    [Theory, MemberData(nameof(Databases))]
    public async Task Text_beyond_the_limit_is_cut_to_fit_and_marked(TestDatabase database)
    {
        using var db = new TestDb(database);
        var ad = Listing(title: new string('t', TitleLimit + 1), company: new string('c', 1000), location: new string('p', PlaceLimit + 50));

        await new ListingStore(db.Context).UpsertAsync([ad], Now);

        var stored = await db.NewContext().Listings.SingleAsync();
        Assert.Equal((TitleLimit, AdvertiserLimit, PlaceLimit), (stored.Title.Length, stored.Company.Length, stored.Location.Length));
        Assert.All(new[] { stored.Title, stored.Company, stored.Location }, text => Assert.EndsWith("…", text));
        Assert.StartsWith(new string('t', TitleLimit - 1), stored.Title);
    }

    [Theory, MemberData(nameof(Databases))]
    public async Task An_advert_seen_again_with_longer_text_is_cut_too(TestDatabase database)
    {
        using var db = new TestDb(database);
        var store = new ListingStore(db.Context);
        await store.UpsertAsync([Listing(externalId: "7")], Now);

        await store.UpsertAsync([Listing(externalId: "7", title: new string('t', 2000), location: new string('p', 2000))], Now.AddHours(6));

        var stored = await db.NewContext().Listings.SingleAsync();
        Assert.Equal((TitleLimit, PlaceLimit, 2), (stored.Title.Length, stored.Location.Length, stored.TimesSeen));
    }

    [Theory, MemberData(nameof(Databases))]
    public async Task A_two_part_character_at_the_cut_is_never_split(TestDatabase database)
    {
        // "🚀" is two UTF-16 units; cutting between them would leave half a character, which PostgreSQL's driver refuses.
        using var db = new TestDb(database);
        var title = new string('t', TitleLimit - 2) + "🚀🚀 and the rest of a long title";

        await new ListingStore(db.Context).UpsertAsync([Listing(title: title)], Now);

        var stored = (await db.NewContext().Listings.SingleAsync()).Title;
        Assert.True(stored.Length <= TitleLimit);
        Assert.Equal(new string('t', TitleLimit - 2) + "…", stored);
        Assert.DoesNotContain(stored, char.IsSurrogate);
    }

    [Theory, MemberData(nameof(Databases))]
    public async Task One_overlong_advert_does_not_fail_the_rest_of_the_run(TestDatabase database)
    {
        using var db = new TestDb(database);
        var board = new OneSearchBoard([
            Listing(externalId: "long", title: "Senior .NET Developer " + new string('x', 600), company: new string('A', 400), location: new string('L', 400)),
            Listing(externalId: "normal")]);

        var run = await new IngestionService([board], new PostcodeTowns(new HttpClient(), new PostcodeCache(), NullLogger<PostcodeTowns>.Instance),
            new ListingStore(db.Context), db.Context, Options.Create(new RoleRadarOptions()), new FixedClock(Now), NullLogger<IngestionService>.Instance)
            .RunAsync(CancellationToken.None);

        Assert.Equal(IngestionOutcome.Complete, run.Outcome);
        Assert.Equal(["long", "normal"], (await db.NewContext().Listings.Select(l => l.ExternalId).ToListAsync()).Order());
    }

    /// <summary>A board whose first search finds these adverts and whose others find nothing.</summary>
    private sealed class OneSearchBoard(IReadOnlyList<JobListing> found) : IJobSource
    {
        private bool _searched;
        public JobSource Source => JobSource.Reed;
        public bool IsConfigured => true;

        public Task<SearchResult> SearchAsync(string keywords, string? location, CancellationToken ct)
        {
            var result = _searched ? SearchResult.Empty : new SearchResult(found);
            _searched = true;
            return Task.FromResult(result);
        }
    }
}
