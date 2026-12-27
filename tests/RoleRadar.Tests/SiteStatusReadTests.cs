using RoleRadar.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Round 3, PR 01: /status shows how many live adverts have been read in full, and the last reading run.</summary>
public sealed class SiteStatusReadTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Counts_live_adverts_read_in_full_and_shows_the_last_run()
    {
        var read = Listing(externalId: "57682088");
        read.SkillNeeds = "+C#;+SQL Server";
        var noneFound = Listing(externalId: "2");
        noneFound.SkillNeeds = "";   // read, no known skill: still read in full
        var unread = Listing(externalId: "57567754");
        var gone = Listing(externalId: "4");   // not live: left out of both counts
        gone.LastSeenAt = Now.AddDays(-30);
        gone.SkillNeeds = "+SQL";
        var closed = Listing(externalId: "5");
        closed.ClosedAt = Now.AddDays(-1);
        _db.Context.Listings.AddRange(read, noneFound, unread, gone, closed);
        _db.Context.StepRuns.AddRange(
            new StepRun { Step = StepRun.Details, StartedAt = Now.AddHours(-12), FinishedAt = Now.AddHours(-12), Due = 9, Done = 9 },
            new StepRun { Step = StepRun.Details, StartedAt = Now.AddHours(-6), FinishedAt = Now.AddHours(-6), Due = 5, Done = 2, Failed = 4, Stopped = "4 failed calls in a row" });
        await _db.Context.SaveChangesAsync();

        var status = await new SiteStatusService(_db.NewContext(), Options.Create(new RoleRadarOptions()), new FixedClock(Now),
            NullLogger<SiteStatusService>.Instance).GetAsync();

        Assert.Equal((2, 3), status.ReadInFull);
        Assert.Equal(67, status.ReadInFullPercent);
        Assert.Equal((5, 2, 4, "4 failed calls in a row"), (status.LastDetailsRun!.Due, status.LastDetailsRun.Done, status.LastDetailsRun.Failed, status.LastDetailsRun.Stopped));
    }

    [Fact]
    public async Task Adds_up_todays_page_checks_and_shows_the_last_run()
    {
        // Round 3, PR 02: "Pages checked today: X, closed: Y, blocked: Z".
        var today = new DateTimeOffset(Now.UtcDateTime.Date, TimeSpan.Zero);
        _db.Context.StepRuns.AddRange(
            new StepRun { Step = StepRun.Pages, StartedAt = today.AddHours(-2), FinishedAt = today.AddHours(-2), Due = 700, Done = 690, Closed = 50 },   // yesterday
            new StepRun { Step = StepRun.Pages, StartedAt = today.AddMinutes(1), FinishedAt = today.AddMinutes(20), Due = 700, Done = 650, Closed = 74, Failed = 2 },
            new StepRun { Step = StepRun.Pages, StartedAt = today.AddMinutes(30), FinishedAt = today.AddMinutes(31), Due = 50, Done = 10, Closed = 1, Failed = 3, Stopped = "blocked" },
            new StepRun { Step = StepRun.Details, StartedAt = today.AddMinutes(40), FinishedAt = today.AddMinutes(41), Due = 9, Done = 9 });
        await _db.Context.SaveChangesAsync();

        var status = await new SiteStatusService(_db.NewContext(), Options.Create(new RoleRadarOptions()), new FixedClock(Now),
            NullLogger<SiteStatusService>.Instance).GetAsync();

        Assert.Equal((660, 75, 5), status.PagesToday);
        Assert.Equal("blocked", status.LastPagesRun!.Stopped);
    }

    [Fact]
    public async Task Lists_live_advertisers_companies_house_didnt_find_most_adverts_first()
    {
        // Round 3, PR 13: "Companies House unmatched advertisers: N (list)".
        var gone = Listing(company: "Old Firm Ltd");
        gone.LastSeenAt = Now.AddDays(-30);
        _db.Context.Listings.AddRange(Listing(company: "Noir"), Listing(company: "Noir"), Listing(company: "NOIR"),
            Listing(company: "Gold Group Ltd"), Listing(company: "Matched Co Ltd"), gone);
        _db.Context.Companies.AddRange(
            new CompanyRecord { PosterKey = Text.PosterKey("Noir"), Found = false, CheckedAt = Now },
            new CompanyRecord { PosterKey = Text.PosterKey("Gold Group Ltd"), Found = false, CheckedAt = Now },
            new CompanyRecord { PosterKey = Text.PosterKey("Matched Co Ltd"), Found = true, CheckedAt = Now },
            new CompanyRecord { PosterKey = Text.PosterKey("Old Firm Ltd"), Found = false, CheckedAt = Now });   // no live adverts
        await _db.Context.SaveChangesAsync();

        var status = await new SiteStatusService(_db.NewContext(), Options.Create(new RoleRadarOptions()), new FixedClock(Now),
            NullLogger<SiteStatusService>.Instance).GetAsync();

        Assert.Equal(2, status.UnmatchedCount);
        Assert.Equal([("Noir", 3), ("Gold Group Ltd", 1)], status.Unmatched!);
    }

    [Fact]
    public async Task With_no_live_adverts_there_is_no_percentage()
    {
        var status = await new SiteStatusService(_db.NewContext(), Options.Create(new RoleRadarOptions()), new FixedClock(Now),
            NullLogger<SiteStatusService>.Instance).GetAsync();

        Assert.Null(status.ReadInFullPercent);
        Assert.Null(status.LastDetailsRun);
    }
}
