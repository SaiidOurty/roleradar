using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// Round 4, PR 12: the advertiser types the Advertisers page uses also decide role scores and Insights, so a job board or
/// a training provider posting "as the employer" never counts as a direct employer.
/// </summary>
public class AdvertiserKindsEverywhereTests
{
    // Made-up adverts: a job board and a training provider that the job board flags as employers, a real employer, an agency.
    private static readonly JobListing Board = Listing(".NET Developer", "eFinancialCareers", PosterType.DirectEmployer, "Leeds", null, null);
    private static readonly JobListing Trainer = Listing("Cyber Security Trainee", "ITOL Recruit", PosterType.DirectEmployer, "Leicester", 24_000, 45_000);
    private static readonly JobListing Employer = Listing("Senior Java Developer", "Example Retail Ltd", PosterType.DirectEmployer, "Bristol", 60_000, 70_000);
    private static readonly JobListing Agency = Listing("Python Data Engineer", "Example Recruitment", PosterType.Agency, "York", null, null);

    private static readonly MarketSnapshot Snapshot = MarketAnalyzer.Analyze([Board, Trainer, Employer, Agency], Now);

    private static IReadOnlyList<string> FlagsOf(JobListing advert) =>
        Snapshot.Roles.Single(r => r.Cluster.Listings.Contains(advert)).Signal.Flags.Select(f => f.Code).ToList();

    [Fact]
    public void Each_advert_has_the_kind_the_advertisers_page_shows()
    {
        Assert.Equal(AdvertiserKind.JobBoard, Snapshot.KindOf(Board));
        Assert.Equal(AdvertiserKind.TrainingOrUnclear, Snapshot.KindOf(Trainer));
        Assert.Equal(AdvertiserKind.DirectEmployer, Snapshot.KindOf(Employer));
        Assert.Equal(AdvertiserKind.Agency, Snapshot.KindOf(Agency));
        Assert.Equal(Snapshot.KindOf(Trainer), Snapshot.AdvertiserFor("ITOL Recruit")!.Kind);
    }

    [Fact]
    public void Only_a_real_direct_employer_gets_the_direct_employer_points()
    {
        Assert.DoesNotContain("direct-employer", FlagsOf(Board));
        Assert.DoesNotContain("direct-employer", FlagsOf(Trainer));
        Assert.Contains("direct-employer", FlagsOf(Employer));
    }

    [Fact]
    public void Pay_transparency_keeps_job_boards_and_training_providers_apart()
    {
        var pay = Insights.PayStated(Snapshot.Roles, Snapshot.KindOf);

        Assert.Equal(
            [(AdvertiserKind.DirectEmployer, 1, 1.0), (AdvertiserKind.Agency, 1, 0.0), (AdvertiserKind.JobBoard, 1, 0.0), (AdvertiserKind.TrainingOrUnclear, 1, 1.0)],
            pay.Groups.Select(g => (g.Kind, g.Adverts, g.Share)));
        Assert.Equal(1.0, pay.DirectShare);   // the employer states pay; the job board's hidden pay isn't counted against employers
    }

    [Fact]
    public void Kinds_with_no_adverts_are_left_out_but_direct_employers_and_agencies_always_show()
    {
        var pay = Insights.PayStated(MarketAnalyzer.Analyze([Agency], Now).Roles);

        Assert.Equal([AdvertiserKind.DirectEmployer, AdvertiserKind.Agency], pay.Groups.Select(g => g.Kind));
        Assert.Equal(0, pay.Groups[0].Adverts);
    }

    [Fact]
    public void A_job_board_registered_on_companies_house_is_not_verified_as_the_employer()
    {
        var record = new CompanyRecord
        {
            PosterKey = Text.PosterKey("eFinancialCareers"), Found = true, Name = "EFINANCIALCAREERS LIMITED", Number = "00000001",
            Status = "active", IncorporatedOn = new DateOnly(2000, 1, 1),
        };

        var flags = CompanyChecks.Flags(Cluster(Board), _ => record, Now, AdvertiserTypes.Plain).Select(x => x.Flag.Code);

        Assert.DoesNotContain("company-verified", flags);
    }
}
