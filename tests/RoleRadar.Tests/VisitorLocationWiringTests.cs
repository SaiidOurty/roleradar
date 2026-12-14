using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Places;

namespace RoleRadar.Tests;

/// <summary>The visitor location service is registered in the real app and answers a postcode from the shipped file (#38).</summary>
public sealed class VisitorLocationWiringTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-visitor-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task The_real_app_resolves_a_postcode_with_no_outgoing_call()
    {
        await using var app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });
        await using var scope = app.Services.CreateAsyncScope();

        var found = await scope.ServiceProvider.GetRequiredService<VisitorLocationService>().ResolveAsync("CB2 1TN");

        Assert.Equal((VisitorLookupStatus.Found, "Using the CB2 area"), (found.Status, found.Message));
        Assert.Same(app.Services.GetRequiredService<VisitorLookupCache>(), app.Services.GetRequiredService<VisitorLookupCache>());
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
