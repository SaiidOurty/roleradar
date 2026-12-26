using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Round 3, PR 06: advertisers labelled from what they post, not just the job board's "posted by employer" flag.</summary>
public class AdvertiserTypesTests
{
    private static readonly DateTimeOffset Today = new(2026, 12, 26, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("eFinancialCareers")]
    [InlineData("CV-Library")]
    [InlineData("Totaljobs Group Ltd")]
    public void A_known_job_board_is_a_job_board_whatever_it_says(string name) =>
        Assert.Equal(AdvertiserKind.JobBoard, AdvertiserTypes.Of(name, PosterType.DirectEmployer, 0, false, null, Today));

    [Fact]
    public void A_months_old_company_posting_in_bulk_as_an_employer_is_unclear()
    {
        // ITOL Recruit: 782 adverts for 22 roles, registered Oct 2026, labelled "Direct employer".
        Assert.True(AdvertiserTypes.IsHighVolume(782, 22));
        Assert.Equal(AdvertiserKind.TrainingOrUnclear,
            AdvertiserTypes.Of("ITOL Recruit", PosterType.DirectEmployer, 0, highVolume: true, new DateOnly(2026, 10, 1), Today));
    }

    [Fact]
    public void Mostly_training_schemes_is_a_training_provider() =>
        Assert.Equal(AdvertiserKind.TrainingOrUnclear, AdvertiserTypes.Of("Acme Academy", PosterType.DirectEmployer, 0.8, false, null, Today));

    [Theory]
    [InlineData(782, 22, true)]
    [InlineData(25, 1, false)]     // too few adverts to say
    [InlineData(200, 25, false)]   // 8 per role
    public void High_volume_needs_over_ten_adverts_a_role(int adverts, int roles, bool expected) =>
        Assert.Equal(expected, AdvertiserTypes.IsHighVolume(adverts, roles));

    [Fact]
    public void An_established_employer_and_an_agency_keep_their_labels()
    {
        Assert.Equal(AdvertiserKind.DirectEmployer, AdvertiserTypes.Of("Ocado Technology", PosterType.DirectEmployer, 0, false, new DateOnly(2001, 1, 1), Today));
        Assert.Equal(AdvertiserKind.Agency, AdvertiserTypes.Of("Noir", PosterType.Agency, 0, true, new DateOnly(2026, 10, 1), Today));
    }

    [Fact]
    public void The_report_card_carries_the_kind_and_the_flag()
    {
        // One job posted 31 times over: 31 adverts for 1 role.
        var adverts = Enumerable.Range(0, 31).Select(i => Listing("Software Developer Trainee", "ITOL Recruit", PosterType.DirectEmployer)).ToArray();
        var company = new CompanyRecord { PosterKey = "itol", Found = true, IncorporatedOn = new DateOnly(2026, 10, 1) };

        var report = Insights.Advertisers([Role(adverts)], 1, _ => company, Now).Single();

        Assert.True(report.HighVolume);
        Assert.Equal(AdvertiserKind.TrainingOrUnclear, report.Kind);
    }

    [Fact]
    public void A_trading_name_matches_the_one_active_company_it_shortens()
    {
        // "Noir" showed as "Not on the register": it trades as Noir Consulting Limited.
        var noir = new CompanyCandidate("12345678", "NOIR CONSULTING LIMITED", "active", new DateOnly(2010, 1, 1), null, "London");

        Assert.Equal("12345678", CompanyChecks.BestMatch("Noir", [noir])?.Number);
        Assert.Equal("noir", CompanyChecks.TradingNameOf("Noir Consulting Limited"));
    }

    [Fact]
    public void Two_companies_fitting_a_trading_name_is_no_match_rather_than_a_guess()
    {
        var a = new CompanyCandidate("1", "NOIR CONSULTING LIMITED", "active", null, null, null);
        var b = new CompanyCandidate("2", "NOIR DIGITAL LTD", "active", null, null, null);

        Assert.Null(CompanyChecks.BestMatch("Noir", [a, b]));
    }

    [Fact]
    public void An_exact_name_still_wins_over_a_trading_name()
    {
        var exact = new CompanyCandidate("1", "NOIR LIMITED", "active", null, null, null);
        var trading = new CompanyCandidate("2", "NOIR CONSULTING LIMITED", "active", null, null, null);

        Assert.Equal("1", CompanyChecks.BestMatch("Noir", [trading, exact])?.Number);
    }
}
