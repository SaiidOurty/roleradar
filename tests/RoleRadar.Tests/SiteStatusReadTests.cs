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
    public async Task With_no_live_adverts_there_is_no_percentage()
    {
        var status = await new SiteStatusService(_db.NewContext(), Options.Create(new RoleRadarOptions()), new FixedClock(Now),
            NullLogger<SiteStatusService>.Instance).GetAsync();

        Assert.Null(status.ReadInFullPercent);
        Assert.Null(status.LastDetailsRun);
    }
}
