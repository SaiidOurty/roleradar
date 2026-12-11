using Microsoft.AspNetCore.Http;
using RoleRadar.Core;
using RoleRadar.Web;
using RoleRadar.Web.Components.Shared;

namespace RoleRadar.Tests;

/// <summary>Display formatting and API parameter parsing in the web project.</summary>
public class WebTests
{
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

    [Fact]
    public void Api_parameters_become_the_shared_role_query()
    {
        var (query, error) = ApiEndpoints.ParseQuery(70, "react", "javascript", true, "Remote", true, "outside", "LikelyReal");

        Assert.Null(error);
        Assert.Equal(new RoleQuery(70, "react", "javascript", true, WorkMode.Remote, true, Ir35.Outside, Verdict.LikelyReal), query);
        Assert.Equal(new RoleQuery(), ApiEndpoints.ParseQuery(null, null, "all", null, null, null, null, null).Query);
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
        var (query, error) = ApiEndpoints.ParseQuery(null, null, category, null, mode, null, ir35, verdict);

        Assert.Null(query);
        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsAssignableFrom<IStatusCodeHttpResult>(error).StatusCode);
    }
}
