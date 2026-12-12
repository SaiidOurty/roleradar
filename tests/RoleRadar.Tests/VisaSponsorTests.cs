using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RoleRadar.Core;
using RoleRadar.Web.Api.Contracts;
using RoleRadar.Infrastructure.Companies;
using RoleRadar.Infrastructure.Data;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class VisaSponsorTests
{
    // The register's real header and row shapes, including a quoted name with a comma and a trading name.
    private static readonly string[] Register =
    [
        "Organisation Name,Town/City,County,Type & Rating,Route",
        " C. BECHSTEIN HALL LIMITED,London,,Worker (A rating),Skilled Worker",
        "F-Secure (UK) Limited,Gerrards Cross,Buckinghamshire,Worker (A rating),Skilled Worker",
        "\"Smith, Jones & Co Ltd\",Leeds,,Worker (A rating),Skilled Worker",
        "Everest Kitchen Ltd T/A Gurkha Swindon,Swindon,Wiltshire,Worker (A rating),Skilled Worker",
        "Acme Software Solutions Ltd,Bristol,,Worker (B rating),Skilled Worker",
        "Seasonal Farms Ltd,Kent,,Temporary Worker (A rating),Seasonal Worker",
        "Seasonal Farms Ltd,Kent,,Worker (A rating),Skilled Worker",
    ];

    private static Dictionary<string, VisaSponsor> Index() => VisaSponsors.Index(Register, new DateOnly(2026, 12, 10));

    [Theory]
    [InlineData("F-Secure (UK) Limited", "f secure")]
    [InlineData("F-SECURE LTD", "f secure")]
    [InlineData("Acme Software Solutions Ltd", "acme software solutions")]
    [InlineData("The Hut Group plc", "hut group")]
    public void Names_are_keyed_by_their_words_not_their_legal_form(string name, string key) =>
        Assert.Equal(key, VisaSponsors.Key(name));

    [Fact]
    public void Descriptive_words_still_count()
    {
        // Text.PosterKey would make these the same; for visas a near match is not good enough.
        Assert.NotEqual(VisaSponsors.Key("Acme Software Solutions Ltd"), VisaSponsors.Key("Acme Ltd"));
    }

    [Fact]
    public void The_register_is_read_with_quoted_names_and_trading_names()
    {
        var index = Index();
        Assert.Equal(8, index.Count); // six organisations; the "T/A" one is filed under its full, company and trading names
        Assert.True(index["smith jones"].CanSponsor);
        Assert.Equal("Leeds", index["smith jones"].Town);
        Assert.True(index["gurkha swindon"].CanSponsor);
        Assert.True(index["everest kitchen"].CanSponsor);
        Assert.Equal(new DateOnly(2026, 12, 10), index["f secure"].ListedOn);
    }

    [Fact]
    public void A_b_rating_cannot_sponsor()
    {
        var acme = Index()["acme software solutions"];
        Assert.True(acme.SkilledWorker);
        Assert.False(acme.CanSponsor);
    }

    [Fact]
    public void An_organisation_on_several_routes_is_one_entry()
    {
        var farms = Index()["seasonal farms"];
        Assert.True(farms.SkilledWorker);
        Assert.True(farms.CanSponsor);
    }

    [Fact]
    public void A_role_counts_only_when_the_employer_itself_advertises_it()
    {
        var index = Index();
        var direct = Cluster(Listing(company: "F-Secure Ltd", poster: PosterType.DirectEmployer));
        var viaAgency = Cluster(Listing(company: "F-Secure Ltd", poster: PosterType.Agency));
        var bRated = Cluster(Listing(company: "Acme Software Solutions", poster: PosterType.DirectEmployer));
        Assert.True(VisaSponsors.SponsorsRole(direct, index));
        Assert.False(VisaSponsors.SponsorsRole(viaAgency, index));
        Assert.False(VisaSponsors.SponsorsRole(bRated, index));
    }

    [Fact]
    public void Job_boards_and_recruiters_posting_as_the_employer_never_count()
    {
        // eFinancialCareers and FDM Group both hold licences, for their own staff.
        string[] register = ["Organisation Name,Town/City,County,Type & Rating,Route",
            "eFinancialCareers Ltd,London,,Worker (A rating),Skilled Worker",
            "FDM Group Ltd,London,,Worker (A rating),Skilled Worker"];
        var index = VisaSponsors.Index(register);
        var board = Listing(company: "eFinancialCareers", poster: PosterType.DirectEmployer);
        var recruiter = Listing(company: "FDM Group", poster: PosterType.DirectEmployer);
        var fdm = new CompanyRecord { PosterKey = "fdm", Found = true, SicCodes = "78109" };

        Assert.Null(VisaSponsors.EmployerSponsor(board, index));
        Assert.NotNull(VisaSponsors.EmployerSponsor(recruiter, index));
        Assert.Null(VisaSponsors.EmployerSponsor(recruiter, index, _ => fdm));
    }

    [Fact]
    public void Analysis_marks_sponsored_roles_and_the_query_filters_them()
    {
        var listings = new List<JobListing>
        {
            Listing(title: ".NET Developer", company: "F-Secure", poster: PosterType.DirectEmployer),
            Listing(title: "Senior C# Engineer", company: "Nobody Ltd", poster: PosterType.DirectEmployer, location: "Leeds"),
        };
        var snapshot = MarketAnalyzer.Analyze(listings, Now, sponsors: Index());
        var sponsored = Assert.Single(new RoleQuery(VisaSponsor: true).Apply(snapshot.Roles));
        Assert.Equal(".NET Developer", sponsored.Cluster.Title);
        Assert.True(RoleSummary.From(sponsored).VisaSponsor);
        Assert.Equal("Gerrards Cross", snapshot.SponsorFor("F-SECURE (UK) LIMITED")?.Town);
    }

    [Fact]
    public void The_current_csv_is_found_on_the_gov_uk_page()
    {
        using var page = JsonDocument.Parse("""
            {"public_updated_at":"2026-12-10T13:22:53+00:00","details":{"attachments":[
              {"content_type":"application/pdf","url":"https://assets.publishing.service.gov.uk/media/x/guide.pdf"},
              {"content_type":"text/csv","url":"https://assets.publishing.service.gov.uk/media/y/Register_-_2026-12-10.csv"}]}}
            """);
        var latest = VisaSponsorClient.ParseLatest(page.RootElement, Now);
        Assert.NotNull(latest);
        Assert.EndsWith("Register_-_2026-12-10.csv", latest.Value.Csv.ToString());
        Assert.Equal(new DateOnly(2026, 12, 10), latest.Value.Date);
    }

    [Fact]
    public void A_page_without_an_update_time_is_dated_by_the_injected_clock()
    {
        using var page = JsonDocument.Parse("""
            {"details":{"attachments":[{"content_type":"text/csv","url":"https://assets.publishing.service.gov.uk/media/y/Register.csv"}]}}
            """);

        Assert.Equal(DateOnly.FromDateTime(Now.UtcDateTime), VisaSponsorClient.ParseLatest(page.RootElement, Now)?.Date);
    }
}

public sealed class VisaSponsorServiceTests : IDisposable
{
    private readonly TestDb _store = new();
    private RoleRadarDbContext _db => _store.Context;

    [Fact]
    public async Task Only_advertisers_on_the_register_are_stored_and_a_new_edition_replaces_them()
    {
        _db.Listings.AddRange(Listing(company: "F-Secure"), Listing(company: "Nobody Ltd"));
        await _db.SaveChangesAsync();
        var service = new VisaSponsorService(_db, new VisaSponsorClient(new HttpClient(), new FixedClock(Now), NullLogger<VisaSponsorClient>.Instance),
            NullLogger<VisaSponsorService>.Instance);

        string[] first = ["Organisation Name,Town/City,County,Type & Rating,Route", "F-Secure Ltd,Gerrards Cross,,Worker (A rating),Skilled Worker", "Other Ltd,York,,Worker (A rating),Skilled Worker"];
        Assert.Equal(1, await service.StoreAsync(first, new DateOnly(2026, 12, 9)));
        Assert.Equal("f secure", Assert.Single(await _db.VisaSponsors.ToListAsync()).Key);

        // F-Secure has lost its licence in the next edition.
        string[] second = ["Organisation Name,Town/City,County,Type & Rating,Route", "Other Ltd,York,,Worker (A rating),Skilled Worker"];
        Assert.Equal(0, await service.StoreAsync(second, new DateOnly(2026, 12, 10)));
        Assert.Empty(await _db.VisaSponsors.ToListAsync());

        var last = await service.LastReadAsync();
        Assert.Equal(new DateOnly(2026, 12, 10), last!.ListedOn);
        Assert.Equal(1, last.Organisations);
    }

    public void Dispose() => _store.Dispose();

    [Theory]
    [InlineData("https://assets.publishing.service.gov.uk/media/x/register.csv", true)]
    [InlineData("https://gov.uk/register.csv", true)]
    [InlineData("https://notgov.uk/register.csv", false)]
    [InlineData("https://gov.uk.evil.example/register.csv", false)]
    [InlineData("http://assets.publishing.service.gov.uk/register.csv", false)]
    public void The_register_is_only_downloaded_over_https_from_gov_uk(string url, bool allowed) =>
        Assert.Equal(allowed, RoleRadar.Infrastructure.Companies.VisaSponsorClient.IsGovUk(new Uri(url)));
}
