using System.Net;
using Microsoft.Data.Sqlite;
using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 15 in the real app: /cv says what it is before anyone uploads, and its file box waits for the page.</summary>
public sealed class CvPageSeoTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-cvseo-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;
    private string _page = "";

    public async Task InitializeAsync()
    {
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });
        _page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/cv"));
    }

    [Fact]
    public void The_title_heading_and_description_say_free_cv_checker()
    {
        Assert.Contains("<title>Free CV checker for UK tech jobs, no sign-up · Role Radar</title>", _page);
        Assert.Matches(@"<h1[^>]*>\s*Free CV checker for UK tech jobs\s*</h1>", _page);
        Assert.Contains($"content=\"{SitePages.Cv.Description}\"", _page);
    }

    [Fact]
    public void The_page_explains_the_checks_the_grade_and_privacy_before_any_upload()
    {
        Assert.Contains("What the CV checker looks at", _page);
        Assert.Contains("It isn't an employer's \"ATS score\"", _page);
        Assert.Contains("Your CV stays yours", _page);
        foreach (var f in CvFaq.All)
        {
            Assert.Contains($"<h3>{f.Question}</h3>", _page);
            Assert.Contains(f.Answer, _page);
        }
        Assert.Contains("\"@type\":\"FAQPage\"", _page.Replace(" ", ""));
    }

    [Fact]
    public void The_file_box_is_off_until_the_page_is_live()
    {
        // The page as first sent, before its live connection: a file chosen now could be lost when the page redraws.
        Assert.Matches(@"<input id=""cv-file""[^>]*\bdisabled\b", _page);
        Assert.Contains("Getting the checker ready", _page);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
