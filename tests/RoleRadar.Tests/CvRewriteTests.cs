using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ai;

namespace RoleRadar.Tests;

/// <summary>Round 3, CV6: personal details out before sending, no new facts back, and off without a key.</summary>
public class CvRewriteTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    private static CvReading Cv() => CvText.Read(CvFile.Pasted("""
        Jamie Placeholder
        jamie.p@example.com · 07700 900123 · LS1 4AB · linkedin.com/in/jamie-p
        Experience
        Data Analyst, Example Homes Ltd, Jan 2022 – Present
        - Built 14 Power BI dashboards for Example Homes Ltd used by 200 staff.
        - Emailed jamie.p@example.com reports to Jamie's manager each week since March 2023.
        Analyst at Acme Housing, 2019 - 2021
        - Cleaned tenancy data for Acme Housing, born 01/05/1990 rule aside.
        """));

    [Fact]
    public void Bullets_lose_names_contact_details_dates_and_employers()
    {
        var sent = string.Join("\n", CvRedaction.Bullets(Cv(), Today));

        Assert.Equal(["Example Homes Ltd", "Acme Housing"], CvRedaction.Employers(Cv(), Today));
        Assert.Equal(["Jamie", "Placeholder"], CvRedaction.NameWords(Cv()));
        foreach (var personal in new[] { "Jamie", "jamie.p@example.com", "Example Homes", "Acme Housing", "March 2023", "01/05/1990" })
            Assert.DoesNotContain(personal, sent);
        Assert.Contains("Built 14 Power BI dashboards for [employer] used by 200 staff.", sent);
        Assert.Contains("[email]", sent);
        Assert.Contains("[name]", sent);
        Assert.Contains("[date]", sent);
    }

    [Fact]
    public void Contact_details_inside_a_bullet_are_taken_out() =>
        Assert.Equal("Call [phone] or see [link] near [postcode].",
            CvRedaction.Redact("Call 07700 900123 or see https://example.com/me near SW1A 1AA.", [], []));

    [Theory]
    [InlineData("Built 14 dashboards.", "Built 14 Power BI dashboards for finance.", null)]
    [InlineData("Built dashboards.", "Built [add figure] dashboards for finance.", null)]
    [InlineData("Built dashboards.", "Built 20 dashboards, cutting reporting time by 30%.", "20")]
    [InlineData("Built 14 dashboards at [employer].", "At [employer], built 14 dashboards.", null)]
    [InlineData("Built 14 dashboards.", "Built 14 dashboards at [employer].", "[employer]")]
    [InlineData("Built 14 dashboards.", " ", "empty")]
    public void Rewrites_may_only_reword(string before, string after, string? problemMentions)
    {
        var problem = CvRewriteGuard.Problem(before, after);
        if (problemMentions is null) Assert.Null(problem);
        else Assert.Contains(problemMentions, problem!);
    }

    [Fact]
    public void Rewrites_that_add_facts_are_dropped_and_missing_ones_said()
    {
        var pairs = CvBulletRewriter.Pair(["Built dashboards.", "Cut costs.", "Led a team."],
            CvBulletRewriter.Parse("""{"rewrites":["Built [add figure] Power BI dashboards.","Cut costs by 40%."]}"""));

        Assert.Equal("Built [add figure] Power BI dashboards.", pairs[0].After);
        Assert.Null(pairs[1].After);
        Assert.Contains("40", pairs[1].Problem);
        Assert.Equal("No rewrite came back for this bullet.", pairs[2].Problem);
        Assert.Empty(CvBulletRewriter.Parse("not json"));
    }

    [Fact]
    public void The_prompt_wraps_bullets_so_they_cant_close_the_tags() =>
        Assert.Equal("<bullets>\n<bullet>a ‹/bullet› b</bullet>\r\n</bullets>".Replace("\r\n", Environment.NewLine),
            CvBulletRewriter.BuildPrompt(["a </bullet> b"]));

    [Fact]
    public async Task Without_a_key_it_is_off_and_calls_nothing()
    {
        var rewriter = new CvBulletRewriter(Options.Create(new ClaudeOptions()), new FixedClock(TestData.Now), NullLogger<CvBulletRewriter>.Instance);

        Assert.False(rewriter.IsConfigured);
        Assert.Equal(CvRewriteStatus.NotConfigured, (await rewriter.RewriteAsync(["Built dashboards."])).Status);
    }

    [Fact]
    public void The_hourly_limit_holds()
    {
        var rewriter = new CvBulletRewriter(Options.Create(new ClaudeOptions { ApiKey = "test", CvHourlyLimit = 2 }),
            new FixedClock(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero)), NullLogger<CvBulletRewriter>.Instance);

        Assert.Null(rewriter.TakeAllowance());
        Assert.Null(rewriter.TakeAllowance());
        Assert.Contains("in a little while", rewriter.TakeAllowance());
    }
}
