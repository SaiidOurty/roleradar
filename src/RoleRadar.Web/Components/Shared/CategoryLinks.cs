using RoleRadar.Core;

namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// The one place that reads and writes the ?category= query value. A page holds a resolved key:
/// a category's key, or null for all of UK tech. Pages default to all of UK tech, as the API and RSS do, and every link
/// states its category, so a link means the same wherever it's opened (#100).
/// </summary>
public static class CategoryLinks
{
    /// <summary>Reads a ?category= value: a category's key, or null (all of UK tech) for "all", none or an unknown value.</summary>
    public static string? Resolve(string? query) => Categories.Find(query)?.Key;

    /// <summary>Display name for a resolved key.</summary>
    public static string NameOf(string? key) => Categories.Find(key)?.Name ?? "UK tech";

    /// <summary>The ?category= value that selects a resolved key: its key, or "all".</summary>
    public static string QueryValue(string? key) => key ?? Categories.AllKey;

    /// <summary>
    /// A link to <paramref name="path"/> showing <paramref name="category"/>, with any other query values
    /// (left out when null) and an optional #fragment.
    /// </summary>
    public static string Href(string path, string? category, string? fragment = null, params (string Name, string? Value)[] query)
    {
        var values = query.Prepend((Name: "category", Value: QueryValue(category)))
            .Where(q => !string.IsNullOrEmpty(q.Value))
            .Select(q => $"{q.Name}={Uri.EscapeDataString(q.Value!)}")
            .ToList();
        return path + (values.Count == 0 ? "" : "?" + string.Join("&", values)) + (fragment is null ? "" : "#" + fragment);
    }
}
