using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// The dark theme: light for everyone unless they switch, remembered in a cookie the server reads so the page arrives in
/// the right colours (no flash), and every text colour readable on its background.
/// </summary>
public sealed partial class SiteThemeTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-theme-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Theory]
    [InlineData("dark", "dark")]
    [InlineData("light", null)]
    [InlineData("purple", null)]
    [InlineData(null, null)]
    public void Only_a_dark_choice_changes_the_theme(string? cookie, string? expected) => Assert.Equal(expected, SiteTheme.From(cookie));

    [Fact]
    public async Task Pages_are_light_unless_the_visitor_chose_dark()
    {
        var page = await _app.Http.GetStringAsync("/");

        Assert.DoesNotContain("data-theme=", HtmlTag(page));
        Assert.Contains("data-theme-toggle", page);
        Assert.Contains("aria-pressed=\"false\"", page);
    }

    [Fact]
    public async Task A_dark_cookie_serves_the_page_dark_so_it_never_flashes_light()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/about");
        request.Headers.Add("Cookie", $"{SiteTheme.CookieName}=dark");

        var page = await (await _app.Http.SendAsync(request)).Content.ReadAsStringAsync();

        Assert.Contains("data-theme=\"dark\"", HtmlTag(page));
        Assert.Contains("aria-pressed=\"true\"", page);
        Assert.Contains("<meta name=\"theme-color\" content=\"#17173a\"", page);
    }

    [Fact]
    public async Task The_cookie_policy_lists_the_theme_cookie()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/cookies"));

        Assert.Contains($"<code>{SiteTheme.CookieName}</code>", page);
    }

    /// <summary>WCAG AA: 4.5 to 1 for text, 3 to 1 for large text and the action colour's own button text.</summary>
    [Theory]
    [InlineData("--ink", "--ground", 4.5)]
    [InlineData("--ink", "--card", 4.5)]
    [InlineData("--ink-2", "--card", 4.5)]
    [InlineData("--ink-3", "--card", 4.5)]
    [InlineData("--ink-3", "--ground", 4.5)]
    [InlineData("--link", "--card", 4.5)]
    [InlineData("--link", "--ground", 4.5)]
    [InlineData("--on-action", "--action", 4.5)]
    [InlineData("--good", "--card", 4.5)]
    [InlineData("--mixed", "--card", 4.5)]
    [InlineData("--bad", "--card", 4.5)]
    [InlineData("--ink", "--lilac", 4.5)]
    [InlineData("--ink-3", "--lilac", 4.5)]   // #174: the role page's lilac card
    [InlineData("--ink-3", "--lagoon", 4.5)]
    [InlineData("--ink-3", "--mint", 4.5)]
    [InlineData("--ink-3", "--butter", 4.5)]
    [InlineData("--ink-3", "--peach", 4.5)]
    [InlineData("--link", "--lilac", 4.5)]
    [InlineData("--ink-2", "--lilac", 4.5)]
    [InlineData("--ink", "--lagoon", 4.5)]
    [InlineData("--ink", "--mint", 4.5)]
    [InlineData("--ink", "--butter", 4.5)]
    [InlineData("--ink", "--peach", 4.5)]
    [InlineData("--good", "--mint", 4.5)]
    [InlineData("--bad", "--peach", 4.5)]
    [InlineData("--mixed", "--butter", 4.5)]
    public void Both_themes_keep_text_readable(string text, string background, double minimum)
    {
        var css = File.ReadAllText(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "wwwroot", "app.css"));
        var light = Variables(Block(css, ":root"));
        var dark = new Dictionary<string, string>(light);
        foreach (var (k, v) in Variables(Block(css, "[data-theme=\"dark\"]"))) dark[k] = v;

        foreach (var (name, theme) in new[] { ("light", light), ("dark", dark) })
        {
            var ratio = Contrast(Colour(theme, text), Colour(theme, background));
            Assert.True(ratio >= minimum, $"{name}: {text} on {background} is {ratio:0.00} to 1, below {minimum}");
        }
    }

    /// <summary>
    /// Round 4, PR 14: the colours real rules use, read from app.css (the last rule naming the selector wins, as in the
    /// browser), measured in both themes. Map cluster numbers were 1.15 to 1 in dark mode, the skill line 2.56.
    /// </summary>
    [Theory]
    [InlineData(".map-cluster.map-cluster", null)]   // its own background
    [InlineData(".role-stack", "--card")]            // on a role card
    public void Rules_that_were_unreadable_in_dark_mode_are_readable_in_both(string selector, string? on)
    {
        var css = File.ReadAllText(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "wwwroot", "app.css"));
        var light = Variables(Block(css, ":root"));
        var dark = new Dictionary<string, string>(light);
        foreach (var (k, v) in Variables(Block(css, "[data-theme=\"dark\"]"))) dark[k] = v;
        var text = Declared(css, selector, "color");
        var background = on ?? Declared(css, selector, "background");

        foreach (var (name, theme) in new[] { ("light", light), ("dark", dark) })
        {
            var ratio = Contrast(Colour(theme, text), Colour(theme, background));
            Assert.True(ratio >= 4.5, $"{name}: {selector} is {text} on {background}, {ratio:0.00} to 1, below 4.5");
        }
    }

    /// <summary>The variable a property is set to by the last rule whose selector list names this selector.</summary>
    private static string Declared(string css, string selector, string property)
    {
        var found = Regex.Matches(css, @"([^{}]+)\{([^{}]*)\}")
            .Where(m => m.Groups[1].Value.Split(',').Any(s => s.Trim() == selector))
            .Select(m => Regex.Match(m.Groups[2].Value, $@"(?:^|;)\s*{Regex.Escape(property)}\s*:\s*var\((--[\w-]+)\)"))
            .LastOrDefault(d => d.Success);
        Assert.True(found is not null, $"No {property}: var(--…) for {selector} in app.css");
        return found!.Groups[1].Value;
    }

    private static string HtmlTag(string page) => HtmlOpen().Match(page).Value;

    private static string Block(string css, string selector)
    {
        var start = css.IndexOf(selector + " {", StringComparison.Ordinal);
        Assert.True(start >= 0, $"No {selector} block in app.css");
        var open = css.IndexOf('{', start);
        return css[(open + 1)..css.IndexOf('}', open)];
    }

    private static Dictionary<string, string> Variables(string block) =>
        CssVariable().Matches(block).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.Trim());

    /// <summary>A #rrggbb value, following var() references.</summary>
    private static (double R, double G, double B) Colour(Dictionary<string, string> theme, string name)
    {
        var value = theme[name];
        for (var hops = 0; value.StartsWith("var(", StringComparison.Ordinal) && hops < 5; hops++) value = theme[value[4..^1].Trim()];
        var hex = HexColour().Match(value);
        Assert.True(hex.Success, $"{name} is \"{value}\", not a #rrggbb colour");
        double Channel(int i) => int.Parse(hex.Groups[1].Value.Substring(i, 2), NumberStyles.HexNumber) / 255.0;
        return (Channel(0), Channel(2), Channel(4));
    }

    private static double Contrast((double R, double G, double B) a, (double R, double G, double B) b)
    {
        static double Lin(double c) => c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        static double Lum((double R, double G, double B) c) => 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
        var (x, y) = (Lum(a), Lum(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [GeneratedRegex("<html[^>]*>")]
    private static partial Regex HtmlOpen();

    [GeneratedRegex(@"(--[a-z0-9-]+)\s*:\s*([^;]+);")]
    private static partial Regex CssVariable();

    [GeneratedRegex("^#([0-9a-fA-F]{6})$")]
    private static partial Regex HexColour();

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
