using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RoleRadar.Infrastructure;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Sources;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// An HttpClient timeout throws TaskCanceledException, which is an OperationCanceledException. It is a failed call
/// to be logged and recorded, not the app shutting down: mistaking one for the other let a slow job board stop the site.
/// </summary>
public sealed class TimeoutTests : IDisposable
{
    private static readonly TimeSpan ClientTimeout = TimeSpan.FromMilliseconds(200);
    private readonly TestDb _db = new();
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-timeout-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task A_job_board_timeout_is_recorded_as_a_failed_run()
    {
        var run = await Ingestion(new HttpClient(new Hanging()) { Timeout = ClientTimeout }).RunAsync(CancellationToken.None);

        Assert.Equal(IngestionOutcome.Failed, run.Outcome);
        Assert.Equal((0, AllSearches), (run.SearchesSucceeded, run.SearchesFailed));
        Assert.Contains("timed out", run.Error);
        Assert.Single(_db.NewContext().IngestionRuns);
    }

    [Fact]
    public async Task Shutting_down_still_stops_a_run()
    {
        using var shutdown = new CancellationTokenSource(ClientTimeout);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ingestion(new HttpClient(new Hanging())).RunAsync(shutdown.Token));
    }

    [Fact]
    public async Task The_worker_keeps_running_when_every_outside_call_times_out()
    {
        var logs = new LogCapture();
        var services = new ServiceCollection().AddLogging(b => b.AddProvider(logs));
        services.AddRoleRadar(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}",
            ["Reed:ApiKey"] = "test-key",
            ["Reed:DetailsRetryPauseSeconds"] = "0",
        }).Build(), runIngestionWorker: false);
        // Every typed client (Reed, Companies House, the visa register, postcodes) talks to a server that never answers.
        services.ConfigureAll<HttpClientFactoryOptions>(o =>
        {
            o.HttpClientActions.Add(c => c.Timeout = ClientTimeout);
            o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = new Hanging());
        });
        await using var provider = services.BuildServiceProvider();
        await provider.InitialiseRoleRadarAsync();
        using (var scope = provider.CreateScope())
        {
            // A live Reed advert whose details are due, so the details step calls Reed too.
            var listing = Listing();
            listing.FirstSeenAt = DateTimeOffset.UtcNow.AddDays(-1);
            listing.LastSeenAt = DateTimeOffset.UtcNow;
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            db.Listings.Add(listing);
            await db.SaveChangesAsync();
        }

        var worker = new IngestionWorker(provider.GetRequiredService<IServiceScopeFactory>(), provider.GetRequiredService<MarketSnapshotService>(),
            provider.GetRequiredService<IOptions<RoleRadarOptions>>(), provider.GetRequiredService<ILogger<IngestionWorker>>());
        await worker.StartAsync(CancellationToken.None);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        // Round 3, PR 01: a details call that times out is a failed call, not an error that ends the step: after four in a
        // row the run stops, saying why, and the rest wait for the next poll.
        while (!logs.Contains("stopped early: 4 failed calls in a row") && !worker.ExecuteTask!.IsCompleted && DateTime.UtcNow < deadline)
            await Task.Delay(50);

        Assert.False(worker.ExecuteTask!.IsCompleted, $"The worker stopped ({worker.ExecuteTask.Status})");
        Assert.True(logs.Contains("stopped early: 4 failed calls in a row (last: no answer from Reed)"));
        await worker.StopAsync(CancellationToken.None);
        using (var scope = provider.CreateScope())
        {
            // The fetch itself was recorded as a failure: every search timed out or was skipped after three in a row did.
            var run = Assert.Single(scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>().IngestionRuns);
            Assert.Equal(IngestionOutcome.Failed, run.Outcome);
            Assert.Equal((0, AllSearches), (run.SearchesSucceeded, run.SearchesFailed));
        }
    }

    private static readonly int AllSearches = Core.Categories.All.Sum(c => c.Searches.Count);

    private IngestionService Ingestion(HttpClient reedHttp) => new(
        [new ReedJobSource(reedHttp, Options.Create(new ReedOptions { ApiKey = "test-key" }), NullLogger<ReedJobSource>.Instance)],
        new PostcodeTowns(new HttpClient(new Hanging()) { Timeout = ClientTimeout }, new PostcodeCache(), NullLogger<PostcodeTowns>.Instance),
        new ListingStore(_db.Context), _db.Context, Options.Create(new RoleRadarOptions()), new FixedClock(Now), NullLogger<IngestionService>.Instance);

    public void Dispose()
    {
        _db.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_file);
    }

    /// <summary>A server that accepts the request and never answers.</summary>
    private sealed class Hanging : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("unreachable");
        }
    }

    private sealed class LogCapture : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public bool Contains(string text) => _messages.Any(m => m.Contains(text, StringComparison.Ordinal));

        public ILogger CreateLogger(string category) => new Logger(_messages);

        public void Dispose() { }

        private sealed class Logger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel level) => true;
            public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format) =>
                messages.Enqueue(format(state, ex));
        }
    }
}
