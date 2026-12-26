using System.Text.Json;
using RoleRadar.Core;
using RoleRadar.Web.Api.Contracts;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// The public API's field names, as the live site returned them when the contracts were introduced. Renaming or
/// dropping a field breaks anyone using the API, so it should fail here first and be done on purpose.
/// </summary>
public class ApiContractTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static string Fields<T>(T value) =>
        string.Join(',', JsonDocument.Parse(JsonSerializer.Serialize(value, Web)).RootElement.EnumerateObject().Select(p => p.Name));

    [Fact]
    public void Roles_keep_their_fields() => Assert.Equal(
        "id,title,category,stack,categoryReason,location,locations,seniority,adverts,posters,agencies,reposts,salary,firstSeen,lastSeen," +
        "score,verdict,flags,visaSponsor,sponsorshipWording,visaPay,applications,workMode,officeDays,contract,ir35,manyPlaces,distance,skills,trainingScheme,url,sources,advertisedLocation,locationCount",
        Fields(RoleSummary.From(Role(Listing()))));

    [Fact]
    public void A_role_lists_its_essential_and_nice_to_have_skills()
    {
        // #162: added at the end, so existing clients reading the earlier fields are unaffected.
        var listing = Listing();
        listing.SkillNeeds = "+C#;+SQL;~Azure";
        var json = JsonDocument.Parse(JsonSerializer.Serialize(RoleSummary.From(Role(listing)), Web)).RootElement.GetProperty("skills");

        Assert.Equal("essential,niceToHave", string.Join(",", json.EnumerateObject().Select(p => p.Name)));
        Assert.Equal(["C#", "SQL"], json.GetProperty("essential").EnumerateArray().Select(e => e.GetString()!));
        Assert.Equal(["Azure"], json.GetProperty("niceToHave").EnumerateArray().Select(e => e.GetString()!));
    }

    [Fact]
    public void A_role_says_where_its_work_mode_seniority_and_skills_came_from()
    {
        // Fix prompt round 2: added at the end; "listing", "advert", "unknown", and for skills "none-found" or "not-read".
        var json = JsonDocument.Parse(JsonSerializer.Serialize(RoleSummary.From(Role(Listing("Senior .NET Developer - Remote"))), Web))
            .RootElement.GetProperty("sources");

        Assert.Equal("workMode,seniority,skills", string.Join(",", json.EnumerateObject().Select(p => p.Name)));
        Assert.Equal(["listing", "listing", "not-read"], json.EnumerateObject().Select(p => p.Value.GetString()!));
    }

    [Fact]
    public void History_keeps_its_fields() => Assert.Equal(
        "day,category,recordedAt,backfilled,liveAdverts,liveRoles,newRoles,repostedRoles,multiAgencyRoles,duplicateShare,agencyShare," +
        "hiddenSalaryShare,medianSalary,salaryRoles,salaryP25,salaryP75,dayRateRoles,dayRateP25,dayRateMedian,dayRateP75,skills",
        Fields(MarketDayDto.From(new MarketDay { Day = new DateOnly(2026, 12, 11), Skills = new() { ["C#"] = 3 } })));

    [Fact]
    public void Stats_keep_their_fields() => Assert.Equal(
        "totalListings,uniqueRoles,duplicateShare,agencyShare,hiddenSalaryShare,repostedRoles,multiAgencyRoles",
        Fields(MarketStatsDto.From(MarketAnalyzer.Analyze([Listing()], Now).Stats)));

    [Fact]
    public void Categories_keep_their_fields() =>
        Assert.Equal("key,name,searches", Fields(CategoryDto.From(Categories.All[0])));

    [Fact]
    public void A_history_day_is_copied_across_unchanged()
    {
        var day = new MarketDay { Day = new DateOnly(2026, 12, 11), Category = "dotnet", LiveAdverts = 536, HiddenSalaryShare = 0.12, MedianSalary = 65_000, Skills = new() { ["C#"] = 3 } };

        Assert.Equal(JsonSerializer.Serialize(day, Web), JsonSerializer.Serialize(MarketDayDto.From(day), Web));
    }
}
