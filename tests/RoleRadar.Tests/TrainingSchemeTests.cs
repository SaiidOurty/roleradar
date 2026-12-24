using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #167 (Feature 6): paid-training schemes get their own label. Wording below is from live ITOL Recruit adverts read on
/// 24 Dec 2026 (reed-57604674, reed-57609860).
/// </summary>
public class TrainingSchemeTests
{
    [Theory]
    [InlineData("Job Guarantee Complete the programme and get a job, or get your course fees back.")]
    [InlineData("We can guarantee you will secure a job upon completion of your study programme, or we will refund you 100% of your course fees back.")]
    [InlineData("We offer flexible payment options, allowing you to spread the cost of your training over 12 months.")]
    public void Adverts_that_talk_about_paying_for_the_course_get_the_code(string text) =>
        Assert.Equal([TrainingScheme.CourseCode], TrainingScheme.Codes(text));

    [Theory]
    [InlineData("Our graduate trainee scheme pays £28,000 from day one, with training on the job.")]
    [InlineData("We cover the cost of certification exams for the team.")]
    [InlineData("Excellent benefits including a training budget.")]
    public void Ordinary_jobs_that_mention_training_dont(string text) =>
        Assert.Empty(TrainingScheme.Codes(text));

    [Fact]
    public void The_course_code_is_kept_from_the_full_advert()
    {
        var listing = Listing("Data Analyst Trainee");

        AdvertText.Apply(listing, new AdvertDetails(null, null, null, null, "Get a job, or get your course fees back."), Now);

        Assert.Contains(TrainingScheme.CourseCode, AdvertText.Codes(listing.TextSignals));
    }

    private static RoleCluster Role(string title, string company, string? signals = null)
    {
        var l = Listing(title, company: company);
        l.PosterType = PosterType.DirectEmployer;
        l.TextSignals = signals;
        return new RoleCluster { Key = "k", Listings = [l] };
    }

    [Fact]
    public void A_role_is_a_scheme_when_its_advert_talks_about_fees_a_known_provider_posts_it_or_a_trainee_title_is_everywhere()
    {
        Assert.NotNull(TrainingScheme.Reason(Role("Junior Developer", "Acme", TrainingScheme.CourseCode), null));
        Assert.Equal("ITOL Recruit is a training provider.", TrainingScheme.Reason(Role("Data Analyst Trainee", "ITOL Recruit"), null));
        Assert.NotNull(TrainingScheme.Reason(Role("Trainee Cyber Security", "\t IT Qualify Ltd T/A IT Certify"), null));   // as Reed spells it
        Assert.Equal("A trainee advert copied into 44 places.",
            TrainingScheme.Reason(Role("Trainee Junior SOC Analyst", "Acme"), new PlaceSpread("Acme", 44)));
    }

    [Fact]
    public void Course_fees_in_the_search_snippet_count_too()
    {
        var role = Role("Software Developer Trainee", "Acme");
        role.Listings[0].Description = "Complete the programme and get a job, or get your course fees back.";

        Assert.Equal("The advert talks about course fees or paying for training.", TrainingScheme.Reason(role, null));
    }

    [Fact]
    public void A_trainee_title_alone_isnt_a_scheme()
    {
        Assert.Null(TrainingScheme.Reason(Role("Graduate Trainee Software Engineer", "Arm"), null));
        Assert.Null(TrainingScheme.Reason(Role("Software Engineer", "Arm"), new PlaceSpread("Arm", 12)));
    }

    [Fact]
    public void A_scheme_is_labelled_and_explained_without_changing_its_score()
    {
        var listing = Listing("Data Analyst Trainee", company: "ITOL Recruit");
        listing.PosterType = PosterType.DirectEmployer;
        var plain = Listing("Data Analyst", company: "Acme");
        plain.PosterType = PosterType.DirectEmployer;

        var scheme = SignalScorer.Score(new RoleCluster { Key = "a", Listings = [listing] }, Now);
        var job = SignalScorer.Score(new RoleCluster { Key = "b", Listings = [plain] }, Now);

        var flag = Assert.Single(scheme.Flags, f => f.Code == TrainingScheme.FlagCode);
        Assert.StartsWith("Training scheme (likely a paid course). ITOL Recruit is a training provider.", flag.Message);
        Assert.Equal(job.Score, scheme.Score);
    }

    [Fact]
    public void People_can_hide_schemes_from_the_list_and_the_api()
    {
        var scheme = Listing("Data Analyst Trainee", company: "ITOL Recruit");
        scheme.PosterType = PosterType.DirectEmployer;
        var job = Listing("Cloud Engineer", company: "Acme", location: "Bristol");
        job.Description = "Run our Azure platform with Terraform and Kubernetes.";
        var snapshot = MarketAnalyzer.Analyze([scheme, job], Now);

        Assert.Equal(2, new RoleQuery().Apply(snapshot.Roles).Count());
        var kept = Assert.Single(new RoleQuery(IncludeTrainingSchemes: false).Apply(snapshot.Roles));
        Assert.Equal("Cloud Engineer", kept.Cluster.Title);

        var link = RoleQueryLink.ReadQueryString("category=all&training=false");
        Assert.False(link.Query.IncludeTrainingSchemes);
        Assert.Equal("category=all&training=false", link.Query.ToQueryString());
        Assert.Equal("training must be true or false.", Assert.Single(RoleQueryLink.ReadQueryString("training=maybe").Problems).Message);
    }
}
