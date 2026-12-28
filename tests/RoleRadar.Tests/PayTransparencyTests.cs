using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class PayTransparencyTests
{
    private static JobListing Advert(string company, bool stated, PosterType poster = PosterType.Agency, string title = "Senior .NET Developer") =>
        Listing(title: title, company: company, poster: poster, min: stated ? 60_000 : null, max: stated ? 70_000 : null);

    [Fact]
    public void Counts_stated_pay_per_advert_overall_and_by_advertiser_type()
    {
        var roles = new[]
        {
            Role(Advert("Acme Recruitment", true), Advert("Bluefin Recruitment", false)),
            Role(Advert("Widget Co", true, PosterType.DirectEmployer)),
            Role(Advert("Widget Co", false, PosterType.DirectEmployer)),
        };

        var summary = Insights.PayStated(roles);

        Assert.Equal(4, summary.Adverts);
        Assert.Equal(2, summary.Stated);
        Assert.Equal(0.5, summary.Share);
        Assert.Equal(0.5, summary.DirectShare);
        Assert.Equal(0.5, summary.AgencyShare);
    }

    [Fact]
    public void A_job_board_guess_is_not_stated_pay()
    {
        var guessed = Advert("Acme Recruitment", true);
        guessed.SalaryIsPredicted = true;

        Assert.Equal(0, Insights.PayStated([Role(guessed)]).Stated);
    }

    [Fact]
    public void Advertisers_are_ranked_by_how_open_they_are_once_they_have_enough_adverts()
    {
        var roles = Enumerable.Range(0, 10).SelectMany(i => new[]
        {
            Role(Listing(company: "Open Ltd", externalId: $"open-{i}")),
            Role(Listing(company: "Closed Recruitment", externalId: $"closed-{i}", min: null, max: null)),
            Role(Listing(company: "Half Recruitment", externalId: $"half-{i}", min: i % 2 == 0 ? 50_000 : null, max: i % 2 == 0 ? 60_000 : null)),
        }).Append(Role(Listing(company: "Tiny Recruitment", min: null, max: null))).ToList();

        Assert.Equal(["Open Ltd", "Half Recruitment", "Closed Recruitment"], Insights.PayStatedByAdvertiser(roles).Select(a => a.Name));
        Assert.Equal(["Closed Recruitment", "Half Recruitment", "Open Ltd"], Insights.PayHiddenByAdvertiser(roles).Select(a => a.Name));
    }

    [Fact]
    public void Each_advertiser_counts_once_per_skill()
    {
        // One bulk agency with 50 adverts stating pay, four advertisers that hide it.
        var bulk = Enumerable.Range(0, 50).Select(i => Role(Listing(company: "Bulk Recruitment", externalId: $"bulk-{i}", description: "C# and .NET on Azure").Read()));
        var others = Enumerable.Range(0, 4).Select(i =>
            Role(Listing(company: $"Hidden {i} Recruitment", externalId: $"hidden-{i}", description: "C# and .NET on Azure", min: null, max: null).Read()));

        var csharp = Insights.PayStatedBySkill([.. bulk, .. others], Categories.AllSkills).Single(r => r.Label == "C#");

        Assert.Equal(5, csharp.Advertisers);
        Assert.Equal(54, csharp.Adverts);
        Assert.Equal(0.2, csharp.Share, 3);
    }

    [Fact]
    public void Skills_from_too_few_advertisers_are_left_out()
    {
        var roles = Enumerable.Range(0, 20).Select(i =>
            Role(Listing(company: $"Firm {i % 4}", externalId: $"f-{i}", description: "C# and .NET on Azure").Read())).ToList();

        Assert.DoesNotContain(Insights.PayStatedBySkill(roles, Categories.AllSkills), r => r.Label == "C#");
    }

    [Theory]
    [InlineData("Data scientist using R and Python", true)]
    [InlineData("Statistical modelling in RStudio", true)]
    [InlineData("Join our R&D team building .NET tools", false)]
    [InlineData("Our R & D lab", false)]
    [InlineData("Work for a great company", false)]
    public void The_r_skill_means_the_language_not_r_and_d(string text, bool mentioned) =>
        Assert.Equal(mentioned, Categories.AllSkills.Single(s => s.Name == "R").IsMentionedIn(Listing(title: "Analyst", description: text)));

    [Fact]
    public void Weeks_use_their_latest_recorded_day_and_skip_empty_days()
    {
        MarketDay Day(int y, int m, int d, double hidden, int live = 100) =>
            new() { Day = new DateOnly(y, m, d), HiddenSalaryShare = hidden, LiveAdverts = live };
        var days = new[]
        {
            Day(2026, 11, 30, 0.6), Day(2026, 12, 4, 0.5),   // week of Mon 30 Nov: Friday's reading
            Day(2026, 12, 7, 0.4), Day(2026, 12, 9, 0.9, live: 0),   // week of Mon 7 Dec: the empty Wednesday is skipped
        };

        var weeks = Insights.PayStatedByWeek(days);

        Assert.Equal([new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 7)], weeks.Select(w => w.Week));
        Assert.Equal(0.5, weeks[0].Share, 3);
        Assert.Equal(0.6, weeks[1].Share, 3);
    }
}
