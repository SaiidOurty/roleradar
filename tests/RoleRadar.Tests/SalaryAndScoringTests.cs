using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class SalaryEstimatorTests
{
    [Fact]
    public void Estimates_from_similar_disclosed_salaries()
    {
        var pool = new[]
        {
            Listing("Senior .NET Developer", "A Recruitment", min: 50_000, max: 60_000),  // 55k
            Listing("Senior C# Developer", "B Recruitment", min: 60_000, max: 70_000),    // 65k
            Listing("Senior .NET Engineer", "C Recruitment", min: 70_000, max: 80_000),   // 75k
            Listing("Junior .NET Developer", "D Recruitment", min: 25_000, max: 30_000),  // excluded: seniority
        };

        var estimate = SalaryEstimator.Estimate("Senior .NET Developer", pool);

        Assert.NotNull(estimate);
        Assert.Equal(65_000, estimate.Median);
        Assert.Equal(60_000, estimate.P25);
        Assert.Equal(70_000, estimate.P75);
        Assert.Equal(3, estimate.SampleSize);
    }

    [Fact]
    public void Returns_null_when_too_few_comparable_salaries()
    {
        var pool = new[] { Listing(min: 60_000, max: 70_000), Listing(company: "Other", min: 50_000, max: 55_000) };
        Assert.Null(SalaryEstimator.Estimate("Senior .NET Developer", pool));
    }

    [Fact]
    public void Ignores_day_rates_predicted_salaries_and_duplicate_adverts()
    {
        var pool = new[]
        {
            Listing(company: "A", min: 500, max: 550),                       // day rate
            new Func<JobListing>(() => { var l = Listing(company: "B"); l.SalaryIsPredicted = true; return l; })(),
            Listing(company: "C", min: 60_000, max: 60_000),
            Listing(company: "C", min: 60_000, max: 60_000),                 // same advertiser + title
            Listing(company: "D", min: 70_000, max: 70_000),
        };
        Assert.Null(SalaryEstimator.Estimate("Senior .NET Developer", pool));
    }
}

public class SignalScorerTests
{
    private static RoleSignal ScoreOf(params JobListing[] listings) =>
        SignalScorer.Score(DuplicateClusterer.Cluster(listings).Single(), Now);

    [Fact]
    public void Fresh_direct_advert_with_salary_is_likely_real()
    {
        var signal = ScoreOf(Listing(company: "Ocado Technology", poster: PosterType.DirectEmployer, firstSeenDaysAgo: 2));
        Assert.Equal(Verdict.LikelyReal, signal.Verdict);
        Assert.Equal(90, signal.Score);
    }

    [Fact]
    public void Repeatedly_reposted_hidden_salary_agency_role_is_flagged()
    {
        var signal = ScoreOf(
            Listing(company: "Acme Recruitment", min: null, max: null, firstSeenDaysAgo: 60),
            Listing(company: "Acme Recruitment", min: null, max: null, firstSeenDaysAgo: 30),
            Listing(company: "Acme Recruitment", min: null, max: null, firstSeenDaysAgo: 5));

        Assert.Equal(Verdict.TreatWithCaution, signal.Verdict);
        Assert.Contains(signal.Flags, f => f.Code == "reposted" && f.Severity == FlagSeverity.High);
        Assert.Contains(signal.Flags, f => f.Code == "long-running");
        Assert.Contains(signal.Flags, f => f.Code == "hidden-salary");
    }

    [Fact]
    public void Multi_agency_role_explains_itself()
    {
        var signal = ScoreOf(
            Listing("Senior .NET Developer", "Acme Recruitment"),
            Listing("Senior C# Developer", "Bright Talent"));
        Assert.Contains(signal.Flags, f => f.Code == "multi-agency" && f.Message.Contains("2 different agencies"));
    }

    [Fact]
    public void Scam_language_drags_the_score_down()
    {
        var signal = ScoreOf(Listing(description: "Remote role! Contact us on WhatsApp. Small training fee applies."));
        Assert.Equal(Verdict.TreatWithCaution, signal.Verdict);
        Assert.Equal(2, signal.Flags.Count(f => f.Severity == FlagSeverity.High));
    }

    [Fact]
    public void Score_is_clamped_to_zero_to_one_hundred()
    {
        var signal = ScoreOf(Listing(
            min: null, max: null, firstSeenDaysAgo: 90,
            description: "WhatsApp us. Training fee. Paid in bitcoin. hr@gmail.com"));
        Assert.Equal(0, signal.Score);
    }
}

public class MarketAnalyzerTests
{
    [Fact]
    public void Stats_summarise_duplication_and_hidden_salaries()
    {
        var listings = new[]
        {
            Listing("Senior .NET Developer", "Acme Recruitment", min: null, max: null),
            Listing("Senior C# Developer", "Bright Talent", min: null, max: null),
            Listing("Junior Data Analyst", "Ocado Technology", PosterType.DirectEmployer,
                description: "Power BI dashboards and Excel reports for the finance team."),
        };

        var snapshot = MarketAnalyzer.Analyze(listings, Now);

        Assert.Equal(3, snapshot.Stats.TotalListings);
        Assert.Equal(2, snapshot.Stats.UniqueRoles);
        Assert.Equal(1, snapshot.Stats.MultiAgencyRoles);
        Assert.Equal(2.0 / 3, snapshot.Stats.HiddenSalaryShare, 3);
        Assert.Equal(2.0 / 3, snapshot.Stats.AgencyShare, 3);
    }
}
