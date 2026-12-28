using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure;
using RoleRadar.Infrastructure.Companies;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Sources;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// One poll of the real worker over the real services: the analysis is rebuilt once, after every step, and only when
/// something changed. The job board is a fake and nothing reaches the network (Companies House is faked where a test
/// needs a step to change something).
/// </summary>
public sealed class PollingRefreshTests : IDisposable
{
    private static readonly TimeSpan PollLimit = TimeSpan.FromSeconds(60);
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-polling-{Guid.NewGuid():N}.db");
    private readonly LogRecorder _logs = new();

    [Fact]
    public async Task A_fetch_that_brings_adverts_rebuilds_the_analysis_once_after_every_step()
    {
        await using var app = await AppAsync(new FakeBoard(works: true));

        await PollAsync(app);

        var rebuilt = Assert.Single(_logs.Starting("Analysis rebuilt in"));
        var ours = OurEntries();
        var at = ours.IndexOf(rebuilt);
        Assert.True(at > ours.FindIndex(e => e.Message.StartsWith("Market history:")), "rebuilt before the follow-up steps");
        Assert.InRange(ours.FindIndex(e => e.Message.StartsWith("Places:")), 0, at - 1);   // places located, then the rebuild
        // Only the town history follows the rebuild, as it reads where the rebuilt analysis places each role (round 4, PR 07b).
        Assert.StartsWith("Town history:", ours[at + 1].Message);
        Assert.StartsWith("Polling finished in", ours[at + 2].Message);   // the last thing the poll did
        using var scope = app.CreateScope();
        Assert.Equal(await scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>().Listings.CountAsync(), rebuilt["Adverts"]);
        Assert.Equal((await app.GetRequiredService<MarketSnapshotService>().GetAsync()).Roles.Count, rebuilt["Roles"]);
        var poll = Assert.Single(_logs.Starting("Polling finished in"));
        Assert.Equal("rebuilt", poll["Analysis"]);
        Assert.IsType<long>(poll["ElapsedMs"]);
    }

    [Fact]
    public async Task A_poll_that_changed_nothing_does_not_rebuild_the_analysis()
    {
        await using var app = await AppAsync(new FakeBoard(works: false));

        await PollAsync(app);

        Assert.Empty(_logs.Starting("Analysis rebuilt in"));
        Assert.Equal("unchanged, not rebuilt", Assert.Single(_logs.Starting("Polling finished in"))["Analysis"]);
    }

    [Fact]
    public async Task A_failed_fetch_still_rebuilds_once_when_a_later_step_changed_the_data()
    {
        await using var app = await AppAsync(new FakeBoard(works: false), companiesHouse: true);
        using (var scope = app.CreateScope())
        {
            // An advertiser due a Companies House check, so that step changes the data even though the fetch fails.
            var listing = Listing(company: "Widget Co Ltd");
            listing.FirstSeenAt = listing.LastSeenAt = DateTimeOffset.UtcNow;
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            db.Listings.Add(listing);
            await db.SaveChangesAsync();
        }

        await PollAsync(app);

        using (var scope = app.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            Assert.Equal(IngestionOutcome.Failed, Assert.Single(db.IngestionRuns).Outcome);
            Assert.True(Assert.Single(db.Companies).Found);
        }
        Assert.Equal(1, Assert.Single(_logs.Starting("Analysis rebuilt in"))["Adverts"]);
        Assert.Equal("rebuilt", Assert.Single(_logs.Starting("Polling finished in"))["Analysis"]);
    }

    [Fact]
    public async Task A_step_that_saves_part_of_its_work_then_crashes_still_leads_to_one_rebuild()
    {
        // The fetch fails, so only the advert details step can change anything. It saves every 25 adverts, and Reed
        // breaks on the 26th.
        await using var app = await AppAsync(new FakeBoard(works: false), reedDetails: new ReedBreakingAfter(25));
        using (var scope = app.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            for (var i = 0; i < 30; i++)
            {
                var listing = Listing(externalId: $"due-{i}", title: $"Senior .NET Developer {i}");
                listing.FirstSeenAt = listing.LastSeenAt = DateTimeOffset.UtcNow;
                db.Listings.Add(listing);
            }
            await db.SaveChangesAsync();
        }

        await PollAsync(app);

        using (var scope = app.CreateScope())
            Assert.Equal(25, await scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>().Listings.CountAsync(l => l.DetailsReadAt != null));
        Assert.Single(_logs.Starting("Reading advert details failed"));
        Assert.Single(_logs.Starting("Analysis rebuilt in"));
        Assert.Equal("rebuilt", Assert.Single(_logs.Starting("Polling finished in"))["Analysis"]);
    }

    /// <summary>The app's own services, with the fake board in place of Reed and Adzuna.</summary>
    /// <param name="reedDetails">Answers Reed's details calls; turns on the details step, which needs a Reed key.</param>
    private async Task<ServiceProvider> AppAsync(FakeBoard board, bool companiesHouse = false, HttpMessageHandler? reedDetails = null)
    {
        var settings = new Dictionary<string, string?> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" };
        if (companiesHouse) settings["CompaniesHouse:ApiKey"] = "test-key";
        if (reedDetails is not null) settings["Reed:ApiKey"] = "test-key";
        var services = new ServiceCollection().AddLogging(b => b.AddProvider(_logs));
        services.AddRoleRadar(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), runIngestionWorker: false);
        services.RemoveAll<IJobSource>();
        services.AddSingleton<IJobSource>(board);
        services.ConfigureAll<HttpClientFactoryOptions>(o => o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = new NoNetwork()));
        if (companiesHouse) services.AddHttpClient<CompaniesHouseClient>().ConfigurePrimaryHttpMessageHandler(() => new FakeCompaniesHouse());
        if (reedDetails is not null) services.AddHttpClient<ReedJobSource>().ConfigurePrimaryHttpMessageHandler(() => reedDetails);
        var provider = services.BuildServiceProvider();
        await provider.InitialiseRoleRadarAsync();
        return provider;
    }

    /// <summary>Runs the worker until its first poll (made at start) has finished.</summary>
    private async Task PollAsync(ServiceProvider app)
    {
        var worker = new IngestionWorker(app.GetRequiredService<IServiceScopeFactory>(), app.GetRequiredService<MarketSnapshotService>(),
            app.GetRequiredService<IOptions<RoleRadarOptions>>(), app.GetRequiredService<ILogger<IngestionWorker>>());
        await worker.StartAsync(CancellationToken.None);
        var deadline = DateTime.UtcNow + PollLimit;
        while (_logs.Starting("Polling finished in").Count == 0 && !worker.ExecuteTask!.IsCompleted && DateTime.UtcNow < deadline)
            await Task.Delay(50);
        await worker.StopAsync(CancellationToken.None);
        Assert.Single(_logs.Starting("Polling finished in"));
    }

    /// <summary>The app's own log entries, in order (EF Core's are left out).</summary>
    private List<LogRecorder.Entry> OurEntries() => [.. _logs.Entries.Where(e => e.Category.StartsWith("RoleRadar.", StringComparison.Ordinal))];

    /// <summary>A job board whose every search finds one .NET advert, or whose every search fails.</summary>
    private sealed class FakeBoard(bool works) : IJobSource
    {
        public JobSource Source => JobSource.Reed;
        public bool IsConfigured => true;

        public Task<SearchResult> SearchAsync(string keywords, string? location, CancellationToken ct) => Task.FromResult(works
            ? new SearchResult([Listing(externalId: $"ad-{keywords}")])
            : new SearchResult([], Error: "The board is down"));
    }

    /// <summary>Companies House knowing one company, Widget Co Limited.</summary>
    private sealed class FakeCompaniesHouse : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.RequestUri!.AbsolutePath.StartsWith("/company/")
                    ? """{"sic_codes":["62012"]}"""
                    : request.RequestUri.Query.Contains("Widget")
                        ? """{"items":[{"title":"WIDGET CO LIMITED","company_number":"07654321","company_status":"active","date_of_creation":"2011-03-04"}]}"""
                        : """{"items":[]}"""),
            });
    }

    /// <summary>Reed answering this many details calls, then failing with an error nothing catches.</summary>
    private sealed class ReedBreakingAfter(int answers) : HttpMessageHandler
    {
        private int _calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Interlocked.Increment(ref _calls) > answers
                ? throw new InvalidOperationException("Reed broke part-way through")
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"jobId":1,"jobTitle":"Senior .NET Developer","jobDescription":"<p>A .NET role.</p>"}"""),
                });
    }

    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException($"Tests never reach the network ({request.RequestUri?.Host}).");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
