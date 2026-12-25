using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Tests;

/// <summary>
/// Fix prompt round 2, PR 8: every role page showed "What is this job really? AI analysis by Claude. When a Claude API
/// key is added, Ping can read the adverts…". The card now shows only when the feature is on (a Claude key is set) and
/// has a stored result for the role; otherwise it is left out completely.
/// </summary>
public sealed class RoleExplainerVisibilityTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-explainer-{Guid.NewGuid():N}.db");
    private readonly List<RealApp> _apps = [];

    public Task InitializeAsync() => Task.CompletedTask;

    private async Task<(RealApp App, string Key)> Start(bool feature, bool stored)
    {
        var settings = new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" };
        if (feature) settings["Claude:ApiKey"] = "test-key";
        var app = await RealApp.StartAsync(settings);
        _apps.Add(app);
        var key = (await app.Services.GetRequiredService<MarketSnapshotService>().GetAsync()).Roles.First().Cluster.Key;
        if (stored)
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            db.RoleInsights.Add(new RoleInsight
            {
                ClusterKey = key, Summary = "A payments team at a high-street bank.", LikelyEndClient = "A UK bank", Sector = "Banking",
                TechStack = "C#, Azure", Seniority = "Senior", Concerns = "Ask which team it is.", Model = "claude-test",
                GeneratedAt = DateTimeOffset.UtcNow.AddDays(-1),
            });
            await db.SaveChangesAsync();
        }
        return (app, key);
    }

    private static async Task<string> Page(RealApp app, string key) => WebUtility.HtmlDecode(await app.Http.GetStringAsync($"/roles/{key}"));

    [Fact]
    public async Task With_the_feature_off_the_card_is_left_out()
    {
        var (app, key) = await Start(feature: false, stored: true);   // even a result stored earlier isn't shown

        var page = await Page(app, key);

        Assert.DoesNotContain("What is this job really?", page);
        Assert.DoesNotContain("When a Claude API key is added", page);
    }

    [Fact]
    public async Task With_the_feature_on_but_no_result_the_card_is_left_out()
    {
        var (app, key) = await Start(feature: true, stored: false);

        Assert.DoesNotContain("What is this job really?", await Page(app, key));
    }

    [Fact]
    public async Task With_the_feature_on_and_a_result_the_card_shows_it()
    {
        var (app, key) = await Start(feature: true, stored: true);

        var page = await Page(app, key);

        Assert.Contains("What is this job really?", page);
        Assert.Contains("A payments team at a high-street bank.", page);
        Assert.Contains("Ask which team it is.", page);
    }

    public async Task DisposeAsync()
    {
        foreach (var app in _apps) await app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
