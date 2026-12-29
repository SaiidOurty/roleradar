using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Employers;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 19: facts about direct employers from the gender pay gap service and the Disability Confident list.</summary>
public class EmployerFactsTests
{
    // Made-up employers and numbers.
    private static readonly EmployerFacts Facts = new(
        [new("01234567", "900", "EXAMPLE WIDGETS LIMITED", "1,000 to 4,999", 8.7m, 12m), new("SC123456", "901", "EXAMPLE SCOTLAND LTD", "250 to 499", -2.1m, null)],
        2025,
        [new("Example Widgets", "Leader"), new("Twin Name Ltd", "Committed"), new("Twin  Name LTD", "Employer"), new("Example Widgets Limited", "Employer")],
        new DateOnly(2026, 9, 1));

    private static CompanyRecord Company(string number, string name) => new() { Found = true, Number = number, Name = name, Status = "active" };

    [Theory]
    [InlineData("01234567"), InlineData(" 1234567 "), InlineData("sc123456")]
    public void The_pay_gap_is_found_by_company_number(string number) => Assert.NotNull(Facts.PayGapFor(number));

    [Theory]
    [InlineData("07654321"), InlineData(""), InlineData(null), InlineData("not-a-number")]
    public void No_report_for_another_or_missing_number(string? number) => Assert.Null(Facts.PayGapFor(number));

    [Fact]
    public void Disability_confident_needs_the_exact_name_with_only_case_and_spacing_ignored()
    {
        Assert.Equal("Leader", Facts.DisabilityConfidentFor("example  WIDGETS")?.Level);
        Assert.Null(Facts.DisabilityConfidentFor("Example Widget"));   // one letter off: unsure, so nothing
        Assert.Null(Facts.DisabilityConfidentFor("Example Widgets Ltd"));   // "Ltd" isn't "Limited"
    }

    [Fact]
    public void A_name_listed_twice_with_different_levels_or_two_names_finding_different_entries_shows_nothing()
    {
        Assert.Null(Facts.DisabilityConfidentFor("Twin Name Ltd"));
        Assert.Null(Facts.DisabilityConfidentFor("Example Widgets", "Example Widgets Limited"));
    }

    [Fact]
    public void Only_a_direct_employer_gets_facts()
    {
        var company = Company("01234567", "EXAMPLE WIDGETS HOLDINGS PLC");

        var direct = Facts.For(AdvertiserKind.DirectEmployer, "Example Widgets", company);
        Assert.Equal(("1,000 to 4,999", "Leader"), (direct.PayGap?.Size, direct.DisabilityConfident?.Level));
        Assert.False(Facts.For(AdvertiserKind.Agency, "Example Widgets", company).Any);
        Assert.False(Facts.For(AdvertiserKind.JobBoard, "Example Widgets", company).Any);
        Assert.False(Facts.For(AdvertiserKind.TrainingOrUnclear, "Example Widgets", company).Any);
    }

    [Fact]
    public void The_report_links_to_the_employers_page_on_the_service() =>
        Assert.Equal("https://gender-pay-gap.service.gov.uk/employers/900", Facts.PayGapFor("01234567")!.Url);

    [Fact]
    public void The_shipped_files_load_with_their_dates()
    {
        var facts = EmployerFactsData.Load();

        Assert.Equal(2025, facts.PayGapYear);
        Assert.Equal(new DateOnly(2026, 9, 1), facts.DisabilityConfidentListed);
        Assert.True(facts.PayGapCount > 9_000, $"{facts.PayGapCount} pay gap reports");
        Assert.True(facts.DisabilityConfidentCount > 18_000, $"{facts.DisabilityConfidentCount} Disability Confident names");
        Assert.Equal("1,000 to 4,999", facts.PayGapFor("09446231")?.Size);   // a public record: Monzo Bank Limited
        Assert.Equal("Committed", facts.DisabilityConfidentFor("Telespazio")?.Level);
        Assert.Null(facts.DisabilityConfidentFor("Cedar"));   // listed, but as a recruitment agency: left out
    }
}

/// <summary>Round 4, PR 19 in the real app: a large direct employer's advert shows its size with a source link; an agency's doesn't.</summary>
public sealed class EmployerFactsPageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-employerfacts-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task A_large_direct_employer_shows_its_size_and_an_agency_with_a_matching_number_shows_nothing()
    {
        var now = DateTimeOffset.UtcNow;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            // Real public records (Companies House numbers on the gender pay gap service); the adverts are made up.
            db.Listings.Add(Advert("direct-1", "Lloyds Bank", PosterType.DirectEmployer, "Kotlin Platform Engineer", now));
            db.Listings.Add(Advert("agency-1", "Example Recruitment", PosterType.Agency, "QA Automation Tester", now, "Bristol"));
            db.Companies.Add(new CompanyRecord { PosterKey = Text.PosterKey("Lloyds Bank"), Found = true, Number = "00002065", Name = "LLOYDS BANK PLC", Status = "active", CheckedAt = now });
            db.Companies.Add(new CompanyRecord { PosterKey = Text.PosterKey("Example Recruitment"), Found = true, Number = "09446231", Name = "EXAMPLE RECRUITMENT LIMITED", Status = "active", CheckedAt = now });
            await db.SaveChangesAsync();
        }
        var snapshot = await _app.Services.GetRequiredService<MarketSnapshotService>().RefreshAsync();

        var direct = await Page(snapshot, "direct-1");
        Assert.Contains("Employs 20,000 or more · median hourly pay gap 37.8% (men paid more)", direct);
        Assert.Contains("href=\"https://gender-pay-gap.service.gov.uk/employers/7727\"", direct);
        Assert.Contains("gender pay gap report, April 2025", direct);

        var agency = await Page(snapshot, "agency-1");
        Assert.DoesNotContain("Lloyds", agency);   // its own role, not grouped with the bank's
        Assert.DoesNotContain("gender pay gap report", agency);
        Assert.DoesNotContain("Employs ", agency);
    }

    [Fact]
    public async Task The_about_page_credits_both_lists_and_their_licence()
    {
        var page = System.Text.RegularExpressions.Regex.Replace(WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/about")), @"\s+", " ");

        Assert.Contains("gender pay gap service</a> (snapshot date 5 April 2025)", page);
        Assert.Contains("Disability Confident employers</a> (September 2026)", page);
        Assert.Contains("Both contain public sector information licensed under the Open Government Licence v3.0.", page);
    }

    private static JobListing Advert(string id, string company, PosterType poster, string title, DateTimeOffset now, string location = "Leeds") => new()
    {
        Source = JobSource.Reed, ExternalId = id, Title = title, Company = company, PosterType = poster, Location = location,
        Url = "https://example.test/job", Description = "Build internal platforms.", FirstSeenAt = now.AddDays(-1), LastSeenAt = now,
    };

    private async Task<string> Page(MarketSnapshot snapshot, string externalId)
    {
        var role = snapshot.Roles.Single(r => r.Cluster.Listings.Any(l => l.ExternalId == externalId));
        return WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/roles/{Uri.EscapeDataString(role.Cluster.Key)}"));
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
