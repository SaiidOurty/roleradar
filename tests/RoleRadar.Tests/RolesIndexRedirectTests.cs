using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Tests;

/// <summary>#148: /roles and /roles/ have no page of their own, so they go to the role list on the home page.</summary>
public sealed class RolesIndexRedirectTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-roles-index-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;
    private HttpClient _noFollow = null!;

    public async Task InitializeAsync()
    {
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });
        _noFollow = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = _app.Http.BaseAddress };
    }

    [Theory]
    [InlineData("/roles")]
    [InlineData("/roles/")]
    public async Task The_roles_folder_redirects_permanently_to_the_role_list(string path)
    {
        using var response = await _noFollow.GetAsync(path);

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Role_pages_themselves_are_untouched()
    {
        var role = (await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync()).Roles.First();

        using var response = await _noFollow.GetAsync($"/roles/{role.Cluster.Key}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public async Task DisposeAsync()
    {
        _noFollow.Dispose();
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
