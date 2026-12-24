using System.Reflection;
using System.Text.RegularExpressions;
using RoleRadar.Web;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #157, moved to Google Analytics in #186: the key actions are sent as named events, only after the visitor accepts, with
/// nothing personal attached.
/// </summary>
public class AnalyticsEventsTests
{
    private static string Read(params string[] path) => File.ReadAllText(Path.Combine([RepoRoot(), .. path]));

    private static string Component(string folder, string name) => Read("src", "RoleRadar.Web", "Components", folder, name + ".razor");

    private static string Prose(string markup) => Regex.Replace(markup, @"\s+", " ");

    private static IEnumerable<string> Names() =>
        typeof(AnalyticsEvents).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetValue(null)!);

    [Theory]
    [InlineData("Pages", "Role", nameof(AnalyticsEvents.AdvertClick))]
    [InlineData("Shared", "AppliedPanel", nameof(AnalyticsEvents.AppliedMark))]
    [InlineData("Shared", "SaveSearchButton", nameof(AnalyticsEvents.SearchSave))]
    [InlineData("Pages", "Check", nameof(AnalyticsEvents.ScamCheck))]
    [InlineData("Shared", "RoleExplainer", nameof(AnalyticsEvents.RoleExplain))]
    [InlineData("Pages", "Home", nameof(AnalyticsEvents.MapView))]
    public void Each_key_action_carries_its_event_name(string folder, string component, string field) =>
        Assert.Contains($"data-track=\"@Analytics.Track(AnalyticsEvents.{field})\"", Component(folder, component));

    [Fact]
    public void Events_are_tagged_only_when_analytics_is_on()
    {
        var on = new SiteAnalytics(new AnalyticsOptions { GoogleMeasurementId = "G-Z65D8Y4JLX", Domain = "roleradar.uk" });
        var off = new SiteAnalytics(new AnalyticsOptions());

        Assert.Equal(AnalyticsEvents.AdvertClick, on.Track(AnalyticsEvents.AdvertClick));
        Assert.Null(off.Track(AnalyticsEvents.AdvertClick));   // Blazor then leaves the attribute out
    }

    [Fact]
    public void Event_names_are_unique_google_style_object_action_words()
    {
        var names = Names().ToList();

        Assert.Equal(6, names.Count);
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.All(names, n => Assert.Matches(new Regex("^[a-z]+_[a-z]+$"), n));
    }

    [Fact]
    public void The_only_property_sent_is_the_advert_source_never_search_or_advert_text()
    {
        var components = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "Components"), "*.razor", SearchOption.AllDirectories)
            .Select(File.ReadAllText).ToList();

        Assert.Equal(["source"], components.SelectMany(f => Regex.Matches(f, @"data-track-([a-z-]+)=").Select(m => m.Groups[1].Value)).Distinct());
        Assert.DoesNotContain(components, f => f.Contains("data-umami", StringComparison.Ordinal));
    }

    [Fact]
    public void The_privacy_page_says_which_clicks_are_counted()
    {
        var privacy = Prose(Component("Pages", "Privacy"));

        Assert.Contains("which advert site it was", privacy);
        Assert.Contains("never what you typed", privacy);
    }
}
