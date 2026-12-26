using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #215: copies of one advert are found by their full text, whatever town, pay or title each copy carries. The adverts
/// here are written for the tests, shaped like the live cases found on 25 Dec 2026: a training provider posting one
/// "Data Science Trainee" advert in Birmingham and Liverpool, and two different "Data Analyst" jobs by one agency in
/// Leicester that share a title, pay and town but not their text.
/// </summary>
public class AdvertFingerprintTests
{
    private static string TraineeAdvert(string town, string pay, string reference) =>
        $"Data Science Trainee, {town}, {pay}. Ref: {reference}. Are you looking to start a career in data? Our " +
        "programme takes people with no experience and trains them in Python, SQL and Power BI over twelve weeks. " +
        "You will learn to clean data, build dashboards and present your findings to a business audience. Once you " +
        "finish the course our recruitment team helps you find your first role with one of our hiring partners, and " +
        "a personal tutor supports you from the first lesson to the day you start work. You will need a good eye for " +
        "detail, a logical mind and the motivation to study around your current commitments. " +
        $"Posted 2 December 2026. Call 0121 496 0000 or email jobs@example.test. ITOL Recruit is acting as an " +
        "employment agency for this vacancy. By applying you agree to our privacy notice.";

    private const string RetailAnalyst =
        "Data Analyst, Leicester, up to £37,000, five days a week in the office. Join a well established retail " +
        "business that supports several consumer brands, using data to improve trading performance, stock " +
        "management and profitability. You will own weekly trading reports, build Power BI dashboards for the buying " +
        "team, and dig into sales and margin data to explain what is changing and why. You will work closely with " +
        "merchandisers and finance, so you need to explain numbers clearly to people who are not analysts. Strong " +
        "SQL and Excel are essential, and retail experience would be a bonus.";

    private const string TransformationAnalyst =
        "Data Analyst, Leicestershire, £30,000 to £37,000, on site four to five days a week. Join an organisation in " +
        "the middle of a significant transformation, where data sits at the heart of how operations are run. You " +
        "will work across large datasets from warehouse and logistics systems, design new operational KPIs with the " +
        "leadership team, and automate manual reporting with Databricks and Python. Experience of process " +
        "improvement and of explaining findings to senior stakeholders is important, as you will be shaping how " +
        "the business measures itself during the change programme.";

    private static double Similarity(string a, string b) =>
        AdvertFingerprint.Similarity(AdvertFingerprint.Parse(a)!, AdvertFingerprint.Parse(b)!);

    [Fact]
    public void Two_copies_of_one_advert_in_different_towns_with_different_pay_have_matching_fingerprints()
    {
        var birmingham = AdvertFingerprint.Of(TraineeAdvert("Birmingham", "£24,000 - £28,000", "ITOL/4417"), "Birmingham");
        var liverpool = AdvertFingerprint.Of(TraineeAdvert("Liverpool", "£22,000 to £26,000", "ITOL/4532"), "Liverpool");

        Assert.True(Similarity(birmingham, liverpool) >= 0.95);
    }

    [Fact]
    public void Two_different_jobs_with_one_title_pay_and_town_have_different_fingerprints()
    {
        var retail = AdvertFingerprint.Of(RetailAnalyst, "Leicester");
        var transformation = AdvertFingerprint.Of(TransformationAnalyst, "Leicestershire");

        Assert.True(Similarity(retail, transformation) < 0.2);
    }

    [Fact]
    public void A_small_edit_to_a_copy_still_matches()
    {
        var original = TraineeAdvert("Birmingham", "£24,000", "A1");
        var edited = original.Replace("twelve weeks", "ten weeks");

        Assert.True(Similarity(AdvertFingerprint.Of(original, "Birmingham"), AdvertFingerprint.Of(edited, "Birmingham")) >= 0.85);
    }

    [Fact]
    public void An_agencys_sign_off_doesnt_make_two_of_its_different_jobs_look_alike()
    {
        const string signOff = " Acme Recruitment is acting as an employment agency for this vacancy. We are an equal " +
                               "opportunities employer and welcome applications from all. By applying you agree to our " +
                               "privacy notice, which explains how we hold your details and how long we keep them.";

        Assert.True(Similarity(AdvertFingerprint.Of(RetailAnalyst + signOff, "Leicester"),
                               AdvertFingerprint.Of(TransformationAnalyst + signOff, "Leicester")) < 0.2);
    }

    [Fact]
    public void Too_little_text_gives_no_fingerprint_and_nothing_to_compare()
    {
        var stored = AdvertFingerprint.Of("C# developer wanted in Leeds. Apply now.", "Leeds");

        Assert.Equal("", stored);
        Assert.Null(AdvertFingerprint.Parse(stored));
        Assert.Null(AdvertFingerprint.Parse(null));
    }

    [Fact]
    public void A_fingerprint_fits_its_column_and_is_the_same_every_time()
    {
        var once = AdvertFingerprint.Of(RetailAnalyst, "Leicester");

        Assert.Equal(AdvertFingerprint.MaxStored, once.Length);
        Assert.Equal(once, AdvertFingerprint.Of(RetailAnalyst, "Leicester"));
    }

    [Fact]
    public void The_fingerprint_is_the_same_size_however_long_the_advert_so_it_cant_hold_the_text()
    {
        var shortAdvert = AdvertFingerprint.Of(RetailAnalyst, "Leicester");
        var longAdvert = AdvertFingerprint.Of(string.Join(" ", Enumerable.Repeat(TransformationAnalyst, 20)), "Leicester");

        Assert.Equal(shortAdvert.Length, longAdvert.Length);
        Assert.DoesNotContain("retail", shortAdvert, StringComparison.OrdinalIgnoreCase);
    }

    private static JobListing Read(JobListing listing, string fullText)
    {
        AdvertText.Apply(listing, new AdvertDetails(null, null, null, null, fullText), Now);
        return listing;
    }

    [Fact]
    public void Copies_of_one_advert_in_two_cities_under_different_titles_are_one_role()
    {
        // Today's snippet rule kept these apart: different towns, titles and pay.
        var listings = new[]
        {
            Read(Listing("Data Science Trainee", "ITOL Recruit", location: "Birmingham", min: 24_000, max: 28_000,
                description: "Data Science Trainee Birmingham, start a career in data", firstSeenDaysAgo: 9),
                TraineeAdvert("Birmingham", "£24,000 - £28,000", "ITOL/4417")),
            Read(Listing("Trainee Data Scientist - No Experience Needed", "ITOL Recruit", location: "Liverpool", min: 22_000, max: 26_000,
                description: "Trainee Data Scientist Liverpool, we will train you", firstSeenDaysAgo: 2),
                TraineeAdvert("Liverpool", "£22,000 to £26,000", "ITOL/4532")),
        };

        var role = Assert.Single(DuplicateClusterer.Cluster(listings));
        Assert.Equal(2, role.Listings.Count);
        Assert.Equal(["Birmingham", "Liverpool"], role.Locations.Order());
    }

    [Fact]
    public void An_agency_copying_another_agencys_advert_is_the_same_role()
    {
        var listings = new[]
        {
            Read(Listing("Data Science Trainee", "ITOL Recruit", location: "Birmingham", description: "Start a career in data"),
                TraineeAdvert("Birmingham", "£24,000", "A1")),
            Read(Listing("Graduate Data Scientist", "Bright Talent", location: "Birmingham", description: "Graduate data role"),
                TraineeAdvert("Birmingham", "£24,000", "BT-77").Replace("ITOL Recruit", "Bright Talent")),
        };

        Assert.Single(DuplicateClusterer.Cluster(listings));
    }

    [Fact]
    public void One_agencys_two_different_jobs_with_one_title_pay_and_town_stay_two_roles()
    {
        var listings = new[]
        {
            Read(Listing("Data Analyst", "Harnham", location: "Leicester", min: 30_000, max: 37_000,
                description: "Data Analyst up to £37,000 Leicester retail", firstSeenDaysAgo: 30), RetailAnalyst),
            Read(Listing("Data Analyst", "Harnham", location: "Leicestershire", min: 30_000, max: 37_000,
                description: "Data Analyst £30,000 - £37,000 transformation", firstSeenDaysAgo: 32), TransformationAnalyst),
        };

        Assert.Equal(2, DuplicateClusterer.Cluster(listings).Count);
    }

    [Fact]
    public void The_same_text_posted_again_months_later_is_not_found_as_a_copy()
    {
        var listings = new[]
        {
            Read(Listing("Data Science Trainee", "ITOL Recruit", location: "Birmingham", description: "Start a career in data",
                firstSeenDaysAgo: 60), TraineeAdvert("Birmingham", "£24,000", "A1")),
            Read(Listing("Data Science Trainee", "ITOL Recruit", location: "Leeds", description: "Your data career starts here",
                firstSeenDaysAgo: 2), TraineeAdvert("Leeds", "£24,000", "A2")),
        };

        Assert.Equal(2, DuplicateClusterer.Cluster(listings).Count);
    }

    [Fact]
    public void Reading_an_advert_stores_its_fingerprint_and_an_advert_not_read_yet_has_none()
    {
        var read = Read(Listing("Data Analyst", location: "Leicester"), RetailAnalyst);
        var unread = Listing("Data Analyst", location: "Leicester");

        Assert.Equal(AdvertFingerprint.Of(RetailAnalyst, "Leicester"), read.Fingerprint);
        Assert.Null(unread.Fingerprint);
    }
}
