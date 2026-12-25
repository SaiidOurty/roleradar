using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>F4.2 (#206): the tracker's overview renders Core's counts and follow-ups, and nothing of its own.</summary>
public class TrackerOverviewCardTests
{
    private static async Task<string> Render(TrackerOverview overview)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<TrackerOverviewCard>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Overview"] = overview })))
            .ToHtmlString());
    }

    private static RoleCluster Role(string key, string title) => new() { Key = key, Listings = [Listing(title: title)] };

    [Fact]
    public async Task Every_stage_is_counted_in_journey_order_and_due_follow_ups_are_named()
    {
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        var due = Applications.Record(Role("reed-1", "Platform Engineer"), null, Now.AddDays(-8));
        var interview = Applications.Move(Applications.Record(Role("reed-2", "Data Analyst"), null, Now), ApplicationStatus.Interview, Now);
        var rejected = Applications.Move(Applications.Record(Role("reed-3", "Tester"), null, Now.AddDays(-20)), ApplicationStatus.Rejected, Now);

        var html = System.Net.WebUtility.HtmlDecode(await Render(Applications.Overview([due, interview, rejected], today)));

        var stages = System.Text.RegularExpressions.Regex.Matches(html, @"<strong>(\d+)</strong> <span>(\w+)</span>").Select(m => $"{m.Groups[2].Value} {m.Groups[1].Value}");
        Assert.Equal(["Interested 0", "Applied 1", "Interview 1", "Offer 0", "Rejected 1"], stages);
        Assert.Contains("2 open applications", html);
        Assert.Contains("1 follow-up due: Platform Engineer.", html);
        Assert.Contains("tracker-stage--offer tracker-stage--none", html);
    }

    [Fact]
    public async Task With_nothing_due_it_says_so() =>
        Assert.Contains("No follow-ups due.", await Render(Applications.Overview([Applications.Interested(Role("reed-1", "Developer"), Now)], DateOnly.FromDateTime(Now.UtcDateTime))));
}
