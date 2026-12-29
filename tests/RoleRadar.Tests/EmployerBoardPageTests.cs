using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 16 in the real app: an advert from an employer's own board says so and links to its own page.</summary>
public sealed class EmployerBoardPageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-employerboard-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task The_role_page_names_the_employer_as_advertiser_and_links_to_its_page()
    {
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            var now = DateTimeOffset.UtcNow;
            db.Listings.Add(new JobListing
            {
                Source = JobSource.Greenhouse, ExternalId = "examplebank:101", Title = "Kotlin Backend Engineer", Company = "Example Bank",
                PosterType = PosterType.DirectEmployer, Location = "London", Url = "https://jobs.example-bank.test/roles/101",
                Description = "Build our payments platform in Kotlin and Go.", FirstSeenAt = now.AddDays(-1), LastSeenAt = now,
            });
            await db.SaveChangesAsync();
        }
        var snapshot = await _app.Services.GetRequiredService<MarketSnapshotService>().RefreshAsync();
        var role = snapshot.Roles.Single(r => r.Cluster.Listings.Any(l => l.ExternalId == "examplebank:101"));

        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/roles/{Uri.EscapeDataString(role.Cluster.Key)}"));

        Assert.Contains("Advertised by the employer", page);
        Assert.Matches(@"href=""https://jobs\.example-bank\.test/roles/101""[^>]*title=""From the employer's own job board \(on Greenhouse\)"">Employer's own page", page);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
