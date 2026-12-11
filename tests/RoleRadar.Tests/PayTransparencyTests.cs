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
    public void Skills_with_too_few_adverts_are_left_out()
    {
        var skills = Categories.AllSkills;
        var roles = Enumerable.Range(0, 10).Select(i => Role(Listing(externalId: $"n-{i}", description: "C# and .NET on Azure"))).ToList();

        var rows = Insights.PayStatedBySkill(roles, skills);

        Assert.Contains(rows, r => r.Label == "C#" && r.Adverts == 10 && r.Share == 1);
        Assert.Empty(Insights.PayStatedBySkill(roles.Take(9).ToList(), skills));
    }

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
