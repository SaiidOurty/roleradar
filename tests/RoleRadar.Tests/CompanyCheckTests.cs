using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Companies;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class CompanyMatchTests
{
    private static CompanyCandidate C(string name, string status = "active", int year = 2010, string number = "01234567") =>
        new(number, name, status, new DateOnly(year, 1, 1), null, "Leeds");

    [Fact]
    public void Names_match_once_legal_suffixes_are_set_aside()
    {
        var match = CompanyChecks.BestMatch("Acme Software Ltd", [C("ACME HOLDINGS LIMITED", number: "1"), C("ACME SOFTWARE LIMITED", number: "2")]);
        Assert.Equal("2", match?.Number);
    }

    [Fact]
    public void An_active_company_beats_a_dissolved_one_with_the_same_name()
    {
        var match = CompanyChecks.BestMatch("Acme Ltd", [C("ACME LIMITED", "dissolved", 1999, "1"), C("ACME LTD", "active", 2015, "2")]);
        Assert.Equal("2", match?.Number);
    }

    [Fact]
    public void A_near_name_is_not_a_match() =>
        Assert.Null(CompanyChecks.BestMatch("Acme Software", [C("ACME SOFTWARE SYSTEMS LIMITED"), C("ACMESOFT LIMITED")]));

    private static CompanyRecord Record(string status = "active", int yearsOld = 10, string? sic = "62012") => new()
    {
        PosterKey = Text.PosterKey("Widget Co Ltd"),
        Found = true,
        Number = "07654321",
        Name = "WIDGET CO LIMITED",
        Status = status,
        IncorporatedOn = DateOnly.FromDateTime(Now.UtcDateTime).AddYears(-yearsOld),
        CeasedOn = status == "dissolved" ? new DateOnly(2021, 5, 1) : null,
        SicCodes = sic,
    };

    private static IReadOnlyList<SignalFlag> FlagsFor(CompanyRecord record, PosterType poster = PosterType.DirectEmployer)
    {
        var role = new RoleCluster { Key = "k", Listings = [Listing(company: "Widget Co Ltd", poster: poster)] };
        return CompanyChecks.Flags(role, name => Text.PosterKey(name) == record.PosterKey ? record : null, Now).Select(f => f.Flag).ToList();
    }

    [Fact]
    public void An_established_direct_employer_is_verified() =>
        Assert.Equal("company-verified", Assert.Single(FlagsFor(Record())).Code);

    [Fact]
    public void A_dissolved_company_is_never_the_match()
    {
        // The real "Noir" agency is "Noir Consulting Limited"; the only exact "Noir" on the register is dissolved.
        Assert.Null(CompanyChecks.BestMatch("Noir", [C("NOIR LIMITED", "dissolved", 2005), C("NOIR CONSULTING LIMITED")]));
        Assert.Empty(FlagsFor(Record("dissolved")));
    }

    [Fact]
    public void A_company_in_liquidation_is_a_warning() =>
        Assert.Equal("company-failing", Assert.Single(FlagsFor(Record("liquidation"))).Code);

    [Fact]
    public void A_brand_new_company_is_a_warning()
    {
        var record = Record();
        record.IncorporatedOn = DateOnly.FromDateTime(Now.UtcDateTime).AddDays(-21);
        Assert.Equal("company-new", Assert.Single(FlagsFor(record)).Code);
    }

    [Fact]
    public void An_employer_registered_as_a_recruitment_business_is_noted() =>
        Assert.Equal("company-is-agency", Assert.Single(FlagsFor(Record(sic: "78109"))).Code);

    [Fact]
    public void Unmatched_advertisers_and_agencies_in_good_standing_add_nothing()
    {
        Assert.Empty(FlagsFor(new CompanyRecord { PosterKey = Text.PosterKey("Widget Co Ltd"), Found = false }));
        Assert.Empty(FlagsFor(Record(), PosterType.Agency));
    }

    [Fact]
    public void Company_flags_change_the_score()
    {
        var role = new RoleCluster { Key = "k", Listings = [Listing(company: "Widget Co Ltd", poster: PosterType.DirectEmployer)] };
        var record = Record("liquidation");
        var without = SignalScorer.Score(role, Now).Score;
        var with = SignalScorer.Score(role, Now, name => Text.PosterKey(name) == record.PosterKey ? record : null).Score;
        Assert.Equal(without - 15, with);
    }

    [Fact]
    public void Search_and_profile_responses_are_parsed()
    {
        using var search = JsonDocument.Parse("""
            {"items":[{"title":"WIDGET CO LIMITED","company_number":"07654321","company_status":"active",
              "date_of_creation":"2011-03-04","address":{"locality":"Leeds"}},
              {"title":"OLD WIDGET LIMITED","company_number":"01111111","company_status":"dissolved",
              "date_of_creation":"1990-01-01","date_of_cessation":"2001-02-03"}]}
            """);
        var found = CompaniesHouseClient.ParseSearch(search.RootElement);
        Assert.Equal(2, found.Count);
        Assert.Equal(new DateOnly(2011, 3, 4), found[0].IncorporatedOn);
        Assert.Equal("Leeds", found[0].Locality);
        Assert.Equal(new DateOnly(2001, 2, 3), found[1].CeasedOn);

        using var profile = JsonDocument.Parse("""{"sic_codes":["62012","78109"]}""");
        Assert.Equal("62012,78109", CompaniesHouseClient.ParseSicCodes(profile.RootElement));
    }
}

public sealed class CompanyCheckServiceTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly RoleRadarDbContext _db;

    public CompanyCheckServiceTests()
    {
        _connection.Open();
        _db = new RoleRadarDbContext(new DbContextOptionsBuilder<RoleRadarDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
    }

    private sealed class FakeRegister(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Paths.Add(request.RequestUri!.PathAndQuery);
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private CompanyCheckService Service(FakeRegister register, string? key = "test-key")
    {
        var options = Options.Create(new CompaniesHouseOptions { ApiKey = key });
        var client = new CompaniesHouseClient(new HttpClient(register), options, NullLogger<CompaniesHouseClient>.Instance);
        return new CompanyCheckService(_db, client, options, Options.Create(new RoleRadarOptions()), new FixedClock(Now),
            NullLogger<CompanyCheckService>.Instance);
    }

    [Fact]
    public async Task Advertisers_are_looked_up_once_and_cached()
    {
        _db.Listings.AddRange(Listing(company: "Widget Co Ltd"), Listing(company: "Widget Co Limited"), Listing(company: "Nobody Trading"));
        await _db.SaveChangesAsync();
        var register = new FakeRegister(r => r.RequestUri!.AbsolutePath.StartsWith("/company/")
            ? Json("""{"sic_codes":["62012"]}""")
            : r.RequestUri.Query.Contains("Widget")
                ? Json("""{"items":[{"title":"WIDGET CO LIMITED","company_number":"07654321","company_status":"active","date_of_creation":"2011-03-04"}]}""")
                : Json("""{"items":[]}"""));

        Assert.Equal(2, await Service(register).RunAsync());
        Assert.Equal(0, await Service(register).RunAsync());   // nothing due until next month

        var records = await _db.Companies.AsNoTracking().ToDictionaryAsync(c => c.PosterKey);
        Assert.True(records[Text.PosterKey("Widget Co Ltd")].Found);
        Assert.Equal("62012", records[Text.PosterKey("Widget Co Ltd")].SicCodes);
        Assert.False(records[Text.PosterKey("Nobody Trading")].Found);
        Assert.Equal(3, register.Paths.Count);   // two searches and one profile
        Assert.All(register.Paths, p => Assert.DoesNotContain("test-key", p));
    }

    [Fact]
    public async Task A_rate_limit_stops_the_run_and_saves_nothing_wrong()
    {
        _db.Listings.Add(Listing(company: "Widget Co Ltd"));
        await _db.SaveChangesAsync();
        var register = new FakeRegister(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));

        Assert.Equal(0, await Service(register).RunAsync());
        Assert.Empty(await _db.Companies.ToListAsync());
    }

    [Fact]
    public async Task Without_a_key_nothing_is_called()
    {
        _db.Listings.Add(Listing(company: "Widget Co Ltd"));
        await _db.SaveChangesAsync();
        var register = new FakeRegister(_ => Json("{}"));

        Assert.Equal(0, await Service(register, key: null).RunAsync());
        Assert.Empty(register.Paths);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
