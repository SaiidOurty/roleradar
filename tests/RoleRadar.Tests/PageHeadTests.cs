using Microsoft.Data.Sqlite;

namespace RoleRadar.Tests;

/// <summary>
/// An interactive page's &lt;PageTitle&gt; must reach the page head (#64). With a static head, Blazor logs "Sections cannot
/// connect across render modes" and the title stays as first rendered; so the head takes the page's own render mode.
/// </summary>
public sealed class PageHeadTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-head-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Theory]
    [InlineData("/", true)]          // interactive pages
    [InlineData("/check", true)]
    [InlineData("/applied", true)]
    [InlineData("/about", false)]    // static pages keep a static head
    [InlineData("/insights", false)]
    public async Task The_head_is_interactive_exactly_when_the_page_is(string path, bool interactive)
    {
        var page = await _app.Http.GetStringAsync(path);
        var head = page[..page.IndexOf("</head>", StringComparison.Ordinal)];

        Assert.Equal(interactive, head.Contains("Blazor:{\"type\":\"server\"", StringComparison.Ordinal));
        Assert.Contains("<title>", head);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
