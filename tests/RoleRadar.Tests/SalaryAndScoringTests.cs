using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class SalaryEstimatorTests
{
    private static RoleCluster Paid(string title, string company, int pay) => Cluster(Listing(title, company, min: pay, max: pay));

    [Fact]
    public void Estimates_from_similar_disclosed_salaries()
    {
        var pool = Enumerable.Range(0, 10)
            .Select(i => Paid(i % 2 == 0 ? "Senior .NET Developer" : "Senior .NET Engineer", $"Agency {i}", 55_000 + i * 2_000))  // 55k–73k
            .Append(Paid("Junior .NET Developer", "Junior Co", 25_000));                                                          // excluded: seniority

        var estimate = SalaryEstimator.Estimate("Senior .NET Developer", pool);

        Assert.NotNull(estimate);
        Assert.Equal(64_000, estimate.Median);
        Assert.Equal(59_500, estimate.P25);
        Assert.Equal(68_500, estimate.P75);
        Assert.Equal(10, estimate.SampleSize);
    }

    [Fact]
    public void Returns_null_when_fewer_than_ten_comparable_roles_state_a_salary() =>
        Assert.Null(SalaryEstimator.Estimate("Senior .NET Developer", Enumerable.Range(0, 9).Select(i => Paid("Senior .NET Developer", $"Agency {i}", 60_000))));

    [Fact]
    public void Ignores_day_rates_and_predicted_salaries_and_counts_each_role_once()
    {
        var predicted = Listing(company: "B", min: 60_000, max: 60_000);
        predicted.SalaryIsPredicted = true;
        var pool = Enumerable.Range(0, 8).Select(i => Paid("Senior .NET Developer", $"Agency {i}", 60_000 + i * 1_000))
            .Append(Paid("Senior .NET Developer", "A", 500))                                                      // day rate
            .Append(Cluster(predicted))
            .Append(Cluster(Listing(company: "C", min: 70_000, max: 70_000), Listing(company: "C", min: 70_000, max: 70_000)));  // one role, two adverts

        Assert.Null(SalaryEstimator.Estimate("Senior .NET Developer", pool));   // 9 roles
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
