using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// Fix prompt round 2, PR 6: new points against a role (one advert text in more than five places, a contract with no
/// rate, three or more re-posts) and for it (a licensed visa sponsor), each with its reason in "Why this score".
/// </summary>
public class VerdictRebalanceTests
{
    // Written for the test: one advert text, the town and pay swapped in, as copied adverts do.
    private static string Advert(string town) =>
        $"Junior Developer, {town}. Join our growing team building booking software for independent gyms and leisure " +
        "centres. You will work on our web app and its APIs with experienced engineers, pair programming and reviewing " +
        "code every day. We are looking for someone who has built a project of their own, knows the basics of C# or " +
        "JavaScript and wants to learn how real products are run, tested and released. Full training is given, with " +
        "a mentor for your first six months, a learning budget and time set aside each week to study.";

    private static JobListing Copy(string town, string company = "Acme Recruitment", int daysAgo = 20)
    {
        var listing = Listing(title: "Junior Developer", company: company, location: town, firstSeenDaysAgo: daysAgo);
        listing.Fingerprint = AdvertFingerprint.Of(Advert(town), town);
        return listing;
    }

    private static readonly string[] Towns = ["Leeds", "Hull", "York", "Derby", "Bristol", "Exeter", "Norwich"];

    private static SignalFlag? Flag(RoleSignal signal, string code) => signal.Flags.SingleOrDefault(f => f.Code == code);

    [Fact]
    public void One_advert_text_in_more_than_five_places_counts_against_the_role()
    {
        var cluster = Cluster(Towns.Take(6).Select(t => Copy(t)).ToArray());

        var flag = Flag(SignalScorer.Score(cluster, Now), "copied-advert");

        Assert.NotNull(flag);
        Assert.Equal(-SignalScorer.CopiedPenalty, flag.Points);
        Assert.Contains("listed in 6 places", flag.Message);
    }

    [Fact]
    public void Five_places_or_different_texts_dont()
    {
        Assert.Null(Flag(SignalScorer.Score(Cluster(Towns.Take(5).Select(t => Copy(t)).ToArray()), Now), "copied-advert"));

        // Six towns, but no advert has been read yet (no fingerprints): nothing is assumed.
        var unread = Towns.Take(6).Select(t => Listing(title: "Junior Developer", location: t, firstSeenDaysAgo: 20)).ToArray();
        Assert.Null(Flag(SignalScorer.Score(Cluster(unread), Now), "copied-advert"));
    }

    [Fact]
    public void Copies_count_whoever_posted_them()
    {
        var cluster = Cluster(Towns.Select((t, i) => Copy(t, company: i % 2 == 0 ? "Acme Recruitment" : "Bluefin Talent")).ToArray());

        Assert.Equal(7, PlaceSpread.CopiedPlaces(cluster));
    }

    [Fact]
    public void A_contract_with_no_rate_counts_against_the_role()
    {
        var doe = Listing(title: "Contract .NET Developer", min: null, max: null, firstSeenDaysAgo: 20);
        var withRate = Listing(title: "Contract .NET Developer", min: 500, max: 550, firstSeenDaysAgo: 20);
        var permanent = Listing(title: ".NET Developer", min: null, max: null, firstSeenDaysAgo: 20);

        var flag = Flag(SignalScorer.Score(Cluster(doe), Now), "contract-no-rate");
        Assert.NotNull(flag);
        Assert.Equal(-SignalScorer.ContractNoRatePenalty, flag.Points);
        Assert.Null(Flag(SignalScorer.Score(Cluster(withRate), Now), "contract-no-rate"));
        Assert.Null(Flag(SignalScorer.Score(Cluster(permanent), Now), "contract-no-rate"));
    }

    [Fact]
    public void Three_reposts_cost_more_than_two()
    {
        JobListing[] Posts(int count) => Enumerable.Range(0, count).Select(i => Listing(firstSeenDaysAgo: 40 - 10 * i)).ToArray();

        Assert.Equal(-30, Flag(SignalScorer.Score(Cluster(Posts(3)), Now), "reposted")!.Points);
        Assert.Equal(-SignalScorer.MaxRepostPenalty, Flag(SignalScorer.Score(Cluster(Posts(4)), Now), "reposted")!.Points);
    }

    [Fact]
    public void A_licensed_visa_sponsor_counts_for_the_role()
    {
        var cluster = Cluster(Listing(poster: PosterType.DirectEmployer, firstSeenDaysAgo: 20));

        var with = SignalScorer.Score(cluster, Now, sponsor: true);
        var without = SignalScorer.Score(cluster, Now);

        Assert.Equal(SignalScorer.SponsorPoints, with.Score - without.Score);
        Assert.Equal(FlagSeverity.Positive, Flag(with, "visa-sponsor")!.Severity);
    }

    [Fact]
    public void The_analyser_gives_sponsor_points_from_the_register()
    {
        var advert = Listing(company: "Woodgrove Bank", poster: PosterType.DirectEmployer, firstSeenDaysAgo: 20);
        var register = VisaSponsors.Index(["Organisation Name,Town/City,County,Type & Rating,Route", "Woodgrove Bank,London,,Worker (A rating),Skilled Worker"]);

        var role = MarketAnalyzer.Analyze([advert], Now, sponsors: register).Roles.Single();

        Assert.NotNull(Flag(role.Signal, "visa-sponsor"));
    }
}
