using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>#167 in the real app: the demo's training scheme is labelled on its page, its card and in the API, and can be hidden.</summary>
public sealed class TrainingSchemePageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-scheme-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task The_scheme_is_labelled_explained_and_can_be_hidden()
    {
        using var roles = JsonDocument.Parse(await _app.Http.GetStringAsync("/api/roles?q=trainee"));
        var scheme = Assert.Single(roles.RootElement.EnumerateArray(), r => r.GetProperty("title").GetString() == "Data Analyst Trainee");
        Assert.True(scheme.GetProperty("trainingScheme").GetBoolean());
        Assert.Contains(TrainingScheme.FlagCode, scheme.GetProperty("flags").EnumerateArray().Select(f => f.GetString()));
        using var hidden = JsonDocument.Parse(await _app.Http.GetStringAsync("/api/roles?q=trainee&training=false"));
        Assert.Empty(hidden.RootElement.EnumerateArray());

        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/roles/{scheme.GetProperty("id").GetString()}"));
        Assert.Contains($"{TrainingScheme.Label}</span>", page);
        Assert.Contains("Schemes like this usually sell a course", page);
        Assert.Contains("<span>Training scheme</span>", page);   // the score badge, instead of a verdict

        var list = WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/?category={scheme.GetProperty("category").GetString()}&q=trainee"));
        Assert.Contains($"<span class=\"chip chip--warn\">{TrainingScheme.Label}</span>", list);
        Assert.Contains("Hide training schemes", list);
        var hiddenList = WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/?category={scheme.GetProperty("category").GetString()}&q=trainee&training=false"));
        Assert.DoesNotContain(">Data Analyst Trainee<", hiddenList);   // neither listed nor used as the page's worked example
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
