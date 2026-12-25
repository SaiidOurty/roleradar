namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// The roles page's sort orders, and which one the visitor's browser remembers (#100). The choice is kept in one
/// first-party cookie, <see cref="CookieName"/>, so the server renders the remembered order on the first load and the
/// list never re-sorts under the visitor. Nothing else is stored in it.
/// </summary>
public static class RoleSort
{
    public const string CookieName = "roleradar.sort";
    public static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(365);

    public const string Score = "score";
    public const string Newest = "newest";
    public const string Posters = "posters";
    /// <summary>Chosen while a place is set, and never remembered: it means nothing without one.</summary>
    public const string Nearest = "nearest";
    /// <summary>Offered once the visitor has a match profile (F6), and never remembered: it means nothing without one.</summary>
    public const string Match = "match";

    public const string Default = Score;

    /// <summary>The sort a cookie (or a choice) holds, when it's one that can be remembered; null otherwise.</summary>
    public static string? Remembered(string? value) => value is Score or Newest or Posters ? value : null;
}
