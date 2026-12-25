using System.Net;
using Microsoft.Data.Sqlite;
using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>#190: the trust pages say Scentro runs Role Radar, as on every Scentro site, and no page calls it a personal portfolio project.</summary>
public sealed class SiteOperatorTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-operator-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public void One_setting_names_the_operator_and_the_inbox()
    {
        Assert.Equal("Scentro", SiteIdentity.Operator);
        Assert.Equal("hello@roleradar.uk", SiteIdentity.ContactEmail);
        Assert.Equal(SiteIdentity.ContactEmail, ContactForm.Inbox);
        Assert.Equal(SiteIdentity.Name, ContactForm.Brand);
    }

    [Theory]
    [InlineData("/privacy")]
    [InlineData("/contact")]
    [InlineData("/terms")]
    [InlineData("/about")]
    public async Task Trust_pages_say_scentro_runs_role_radar(string path)
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync(path));

        Assert.Contains("Role Radar is run by Scentro", page);
        Assert.DoesNotContain("portfolio project", page);
        // The footer links the code at github.com/SaiidOurty/roleradar on purpose; the name itself is no longer on the page.
        Assert.DoesNotContain("Saïd Ourty", page);
        Assert.DoesNotContain("Said Ourty", page);
    }

    [Fact]
    public async Task The_privacy_policy_names_the_data_controller_and_how_to_reach_it()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/privacy"));

        Assert.Contains("Scentro is the data controller", page);
        Assert.Contains("href=\"mailto:hello@roleradar.uk\"", page);
    }

    [Fact]
    public async Task The_organization_data_has_the_contact_email_and_no_code_repository_as_its_profile()
    {
        var page = await _app.Http.GetStringAsync("/");

        Assert.Contains("\"@type\":\"Organization\"", page);
        Assert.Contains("\"email\":\"hello@roleradar.uk\"", page);
        Assert.DoesNotContain("sameAs", page);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
