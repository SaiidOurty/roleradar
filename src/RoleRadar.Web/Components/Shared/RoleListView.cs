namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// The roles page's "List | Map" choice (#88), kept in the link as <c>view=map</c> (the list, the default, leaves it out).
/// It's how the roles are shown, not which roles: it stays out of a saved search's identity, like sort and live-only.
/// </summary>
public static class RoleListView
{
    public const string Parameter = "view";
    public const string Map = "map";

    /// <summary>True for the map, false for the list (no value, or "list"); null for a value the page can't use.</summary>
    public static bool? Read(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "list" => false,
        Map => true,
        _ => null,
    };
}
