using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Web.Health;

namespace RoleRadar.Tests;

/// <summary>
/// Round 4, PR 08: during a rolling deploy the new copy gets traffic only once /health says it has warmed up, and while
/// two copies overlap only one of them polls the job boards.
/// </summary>
public sealed class DeployReadinessTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-ready-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _file, _file + "-wal", _file + "-shm" })
            if (File.Exists(f)) File.Delete(f);
    }

    [Fact]
    public async Task Health_is_503_until_the_warm_up_has_run_then_200()
    {
        // No warm-up, so nothing marks the copy ready: as a new copy is while its analysis is still loading.
        await using var app = await RealApp.StartAsync(
            new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" },
            services =>
            {
                foreach (var warmUp in services.Where(d => d.ImplementationType == typeof(SnapshotWarmUp)).ToList())
                    services.Remove(warmUp);
            },
            waitUntilReady: false);

        var starting = await app.Http.GetAsync("/health");
        var details = await app.Http.GetStringAsync("/health/details");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, starting.StatusCode);
        Assert.Equal("Starting", await starting.Content.ReadAsStringAsync());
        Assert.DoesNotContain(HealthEndpoints.Ready, details);   // the details report is about the data, not start-up

        app.Services.GetRequiredService<StartupReadiness>().MarkReady();
        var ready = await app.Http.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal("Healthy", await ready.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// Starting isn't a fault: it must not be logged as an error ("fail:"), which the CI page check counts as a failure and
    /// which made CI fail now and then when Docker asked /health during the warm-up.
    /// </summary>
    [Fact]
    public async Task Starting_is_not_logged_as_an_error()
    {
        var logs = new CapturingLoggerProvider();
        var services = new ServiceCollection().AddLogging(b => b.AddProvider(logs)).AddSingleton(new StartupReadiness(false));
        services.AddHealthChecks().AddCheck<StartupReadinessCheck>(HealthEndpoints.Ready, tags: [HealthEndpoints.Ready]);
        await using var provider = services.BuildServiceProvider();
        var health = provider.GetRequiredService<Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckService>();

        var starting = await health.CheckHealthAsync();
        provider.GetRequiredService<StartupReadiness>().MarkReady();
        var ready = await health.CheckHealthAsync();

        Assert.Equal(Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded, starting.Status);
        Assert.Equal(Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Healthy, ready.Status);
        Assert.DoesNotContain(logs.Levels, l => l >= Microsoft.Extensions.Logging.LogLevel.Error);
        Assert.Contains(Microsoft.Extensions.Logging.LogLevel.Warning, logs.Levels);   // still visible in the log, as a warning
    }

    private sealed class CapturingLoggerProvider : Microsoft.Extensions.Logging.ILoggerProvider, Microsoft.Extensions.Logging.ILogger
    {
        public System.Collections.Concurrent.ConcurrentBag<Microsoft.Extensions.Logging.LogLevel> Levels { get; } = [];
        public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Levels.Add(logLevel);
        public void Dispose() { }
    }

    [Fact]
    public async Task The_warm_up_marks_the_copy_ready_once_the_analysis_is_built()
    {
        await using var app = await RealApp.StartAsync(
            new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });   // waits for /health

        Assert.True(app.Services.GetRequiredService<StartupReadiness>().IsReady);
        Assert.NotNull(app.Services.GetRequiredService<MarketSnapshotService>().Current);   // warm: the first visitor doesn't wait
    }

    [Fact]
    public async Task Told_to_stop_it_keeps_answering_for_the_drain_time()
    {
        await using var app = await RealApp.StartAsync(new Dictionary<string, string>
        {
            ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}",
            ["RoleRadar:ShutdownDrainSeconds"] = "3",
        });
        var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();

        var stopping = Task.Run(lifetime.StopApplication);   // as Docker's stop signal does; it waits out the drain
        await Task.Delay(500);
        var during = await app.Http.GetAsync("/health");

        Assert.True(lifetime.ApplicationStopping.IsCancellationRequested);
        Assert.Equal(HttpStatusCode.OK, during.StatusCode);   // still serving the requests already on their way
        await stopping.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task On_sqlite_every_poll_gets_its_turn()
    {
        using var db = new TestDb(TestDatabase.Sqlite);
        await using var first = await IngestionLock.TryTakeAsync(db.Context);
        await using var second = await IngestionLock.TryTakeAsync(db.NewContext());

        Assert.NotNull(first);
        Assert.NotNull(second);
    }

    [PostgresFact]
    public async Task On_postgresql_only_one_copy_polls_at_a_time()
    {
        using var db = new TestDb(TestDatabase.Postgres);
        await using var oldCopy = db.NewContext();
        await using var newCopy = db.NewContext();

        var oldTurn = await IngestionLock.TryTakeAsync(oldCopy);
        Assert.NotNull(oldTurn);
        Assert.Null(await IngestionLock.TryTakeAsync(newCopy));   // the old copy is polling: the new one skips

        await oldTurn.DisposeAsync();
        await using var newTurn = await IngestionLock.TryTakeAsync(newCopy);
        Assert.NotNull(newTurn);   // released as soon as the old copy's poll ends
    }
}
