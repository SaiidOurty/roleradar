using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http;
using RoleRadar.Core;
using RoleRadar.Web;
using RoleRadar.Web.Components.Shared;

using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Display formatting and API parameter parsing in the web project.</summary>
public class WebTests
{
    [Theory]
    [InlineData(RoleRadar.Infrastructure.Data.IngestionOutcome.Complete, 48, 0, 0, "OK")]
    [InlineData(RoleRadar.Infrastructure.Data.IngestionOutcome.Complete, 48, 0, 1, "OK, 1 retry")]
    [InlineData(RoleRadar.Infrastructure.Data.IngestionOutcome.Partial, 45, 3, 7, "Partial: 3 of 48 searches failed, 7 retries")]
    [InlineData(RoleRadar.Infrastructure.Data.IngestionOutcome.Failed, 0, 48, 6, "Failed, 6 retries")]
    public void A_fetch_says_whether_it_was_complete_partial_or_failed(
        RoleRadar.Infrastructure.Data.IngestionOutcome outcome, int succeeded, int failed, int retries, string text) =>
        Assert.Equal(text, UiFormat.RunResult(new() { Outcome = outcome, SearchesSucceeded = succeeded, SearchesFailed = failed, Retries = retries }));

    [Theory]
    [InlineData(59_048, "£59k")]      // used to print £59.0k
    [InlineData(59_863, "£59.9k")]
    [InlineData(60_000, "£60k")]
    [InlineData(1_000, "£1k")]
    [InlineData(835, "£835")]
    [InlineData(0, "£0")]
    public void Money_is_in_thousands_without_a_trailing_zero(decimal value, string text) =>
        Assert.Equal(text, UiFormat.Money(value));

    [Theory]
    [InlineData(835, "+£0.8k")]       // used to print +£835 next to +£3.6k
    [InlineData(-2_400, "−£2.4k")]
    [InlineData(6_000, "+£6k")]
    [InlineData(30_663, "+£30.7k")]
    [InlineData(49, "±£0")]
    [InlineData(0, "±£0")]
    public void Money_differences_read_alike_down_a_column(decimal value, string text) =>
        Assert.Equal(text, UiFormat.MoneyDiff(value));

    [Fact]
    public void Ago_counts_uk_calendar_days()
    {
        var now = new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
        Assert.Equal("today", UiFormat.Ago(now.AddHours(-8), now));
        Assert.Equal("yesterday", UiFormat.Ago(now.AddHours(-10), now));   // 23:00 the evening before
        Assert.Equal("3 days ago", UiFormat.Ago(now.AddDays(-3), now));
        Assert.Equal("5 weeks ago", UiFormat.Ago(now.AddDays(-35), now));
    }

    [Theory]
    [InlineData(-90, "0 min")]
    [InlineData(0, "0 min")]
    [InlineData(59 * 60, "59 min")]
    [InlineData(3600 + 10 * 60, "1 h 10 min")]
    [InlineData(23 * 3600 + 59 * 60, "23 h 59 min")]
    [InlineData(3 * 86400 + 4 * 3600, "3 d 4 h")]
    public void Elapsed_time_reads_naturally(int seconds, string expected) =>
        Assert.Equal(expected, UiFormat.Elapsed(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Api_parameters_become_the_shared_role_query()
    {
        var (query, error) = new RoleFilter
        {
            MinScore = 70, Q = "react", Category = "javascript", Sponsor = true, Mode = "Remote", Contract = true, Ir35 = "outside", Verdict = "LikelyReal",
        }.Parse();

        Assert.Null(error);
        Assert.Equal(new RoleQuery(70, "react", "javascript", true, WorkMode.Remote, true, Ir35.Outside, Verdict.LikelyReal), query);
        Assert.Equal(new RoleQuery(), new RoleFilter { Category = "all" }.Parse().Query);
    }

    [Theory]
    [InlineData("nope", null, null, null)]
    [InlineData(null, "2", null, null)]          // numbers would otherwise parse as enum values
    [InlineData(null, "unknown", null, null)]
    [InlineData(null, null, "maybe", null)]
    [InlineData(null, null, null, "1")]
    [InlineData(null, null, null, "great")]
    public void Bad_api_parameters_are_a_400(string? category, string? mode, string? ir35, string? verdict)
    {
        var (query, error) = new RoleFilter { Category = category, Mode = mode, Ir35 = ir35, Verdict = verdict }.Parse();

        Assert.Null(query);
        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsAssignableFrom<IStatusCodeHttpResult>(error).StatusCode);
    }

    [Fact]
    public void A_card_says_how_far_a_role_is_or_why_it_cant()
    {
        var office = Role(Listing(location: "Cambridge"), Listing(location: "Ely"));
        var remote = Role(Listing(location: "Remote"));

        Assert.Equal("about 12 miles · Ely", UiFormat.PlacesFrom(office, new RoleDistance("Ely", 12.3)));
        Assert.Equal("under 1 mile · Cambridge", UiFormat.PlacesFrom(office, new RoleDistance("Cambridge", 0.2)));
        Assert.Equal("Cambridge +1 · location not precise", UiFormat.PlacesFrom(office, null));
        Assert.Equal("Remote (UK)", UiFormat.PlacesFrom(remote, new RoleDistance("Leeds", 3)));
    }

    [Fact]
    public void Distance_parameters_join_the_query_and_near_is_looked_up_afterwards()
    {
        var (query, error) = new RoleFilter { Near = "CB2", Radius = 10, Remote = false, Unlocated = true }.Parse();

        Assert.Null(error);
        Assert.Equal(new RoleQuery(Radius: 10, IncludeRemote: false, IncludeUnlocated: true), query);
        Assert.Equal(new RoleQuery(), new RoleFilter { Near = "Cambridge" }.Parse().Query);
    }

    [Theory]
    [InlineData("CB2 1TN", null, null, "send CB2, not a full postcode")]
    [InlineData("cb21tn", null, null, "send CB2, not a full postcode")]
    [InlineData("CB2", 7, null, "radius must be 5, 10, 25, 50, 100")]
    [InlineData(null, 10, null, "need near")]
    [InlineData(null, null, false, "need near")]
    public void Bad_distance_parameters_are_a_400_that_says_why(string? near, int? radius, bool? remote, string says)
    {
        var (query, error) = new RoleFilter { Near = near, Radius = radius, Remote = remote }.Parse();

        Assert.Null(query);
        var problem = Assert.IsType<ProblemHttpResult>(error);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Contains(says, problem.ProblemDetails.Detail);
    }

    [Theory]
    [InlineData("dotnet", null, "/insights?category=dotnet")]         // every link states its category (#100)
    [InlineData(null, null, "/insights?category=all")]
    [InlineData("python", "ons", "/insights?category=python#ons")]
    public void Category_links_spell_the_category_one_way(string? category, string? fragment, string href) =>
        Assert.Equal(href, CategoryLinks.Href("/insights", category, fragment));

    [Fact]
    public void Category_links_keep_other_query_values_and_drop_empty_ones()
    {
        Assert.Equal("/advertisers?category=all&sort=reposts", CategoryLinks.Href("/advertisers", null, null, ("sort", "reposts")));
        Assert.Equal("/advertisers?category=dotnet", CategoryLinks.Href("/advertisers", "dotnet", null, ("sort", null)));
    }

    [Theory]
    [InlineData("all", null)]
    [InlineData("python", "python")]
    [InlineData(null, null)]              // no category: all of UK tech, as in the API and RSS (#100)
    [InlineData("nonsense", null)]
    [InlineData("DOTNET", "dotnet")]
    public void A_category_query_value_resolves_to_a_key_or_all(string? query, string? key) =>
        Assert.Equal(key, CategoryLinks.Resolve(query));

    [Theory]
    [InlineData(0, "0 roles")]
    [InlineData(1, "1 role")]
    [InlineData(3, "3 roles")]
    public void Counts_have_the_right_word(int count, string text) => Assert.Equal(text, UiFormat.Count(count, "role"));

    [Fact]
    public void Irregular_plurals_can_be_given() => Assert.Equal("have", UiFormat.Plural(2, "has", "have"));
}
