namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// The dark theme's choice. Light is the default for everyone; a visitor who switches to dark gets the
/// <see cref="CookieName"/> cookie (set by js/theme.js), which the server reads to send the page dark from the first
/// byte, so it never flashes light. Nothing personal: only "dark" or "light".
/// </summary>
public static class SiteTheme
{
    public const string CookieName = "roleradar.theme";
    public const string Dark = "dark";

    /// <summary>The browser bar colour for each theme: the dark one matches the dark ground in app.css.</summary>
    public const string LightBarColour = "#dbf2f4";
    public const string DarkBarColour = "#17173a";

    /// <summary>"dark" when the visitor chose it; null (light) for anything else, including no cookie.</summary>
    public static string? From(string? cookie) => cookie == Dark ? Dark : null;
}
