namespace RoleRadar.Core;

/// <summary>What importing searches did: the list to keep, and how many were added.</summary>
public sealed record SavedSearchMerge(IReadOnlyList<SavedSearch> Searches, int Added);

/// <summary>The rules for a browser's list of <see cref="SavedSearch"/>es: one per search, a size limit, and imports.</summary>
public static class SavedSearches
{
    public const int MaxSearches = 20;
    public const int MaxNameLength = 60;

    /// <summary>Longest query kept: far more than any search's parameters need.</summary>
    public const int MaxQueryLength = 1_000;

    public const int MaxIdLength = 64;

    /// <summary>The saved search with exactly this query, if any.</summary>
    public static SavedSearch? Find(IReadOnlyList<SavedSearch> saved, string query) =>
        saved.FirstOrDefault(s => string.Equals(s.Query, query, StringComparison.Ordinal));

    /// <summary>The list with <paramref name="search"/> added, or the same list and why not.</summary>
    public static (IReadOnlyList<SavedSearch> Searches, string? Error) Add(IReadOnlyList<SavedSearch> saved, SavedSearch search)
    {
        if (Find(saved, search.Query) is { } existing) return (saved, $"That search is already saved as “{existing.Name}”.");
        if (saved.Count >= MaxSearches) return (saved, $"You can save up to {MaxSearches} searches. Delete one on your searches page first.");
        return ([.. saved, search with { Name = CleanName(search.Name) ?? search.Name }], null);
    }

    /// <summary>The list with one search renamed; a blank name changes nothing, a long one is cut.</summary>
    public static IReadOnlyList<SavedSearch> Rename(IReadOnlyList<SavedSearch> saved, string id, string name) =>
        CleanName(name) is { } clean ? saved.Select(s => s.Id == id ? s with { Name = clean } : s).ToList() : saved;

    public static IReadOnlyList<SavedSearch> Remove(IReadOnlyList<SavedSearch> saved, string id) =>
        saved.Where(s => s.Id != id).ToList();

    /// <summary>
    /// Adds imported searches that aren't saved yet (by id or by search), up to the limit. Saved ones are never
    /// replaced, so an old file can't undo a rename or reset what's new.
    /// </summary>
    public static SavedSearchMerge Merge(IReadOnlyList<SavedSearch> saved, IReadOnlyList<SavedSearch> imported)
    {
        var merged = saved.ToList();
        foreach (var search in imported)
        {
            if (merged.Count >= MaxSearches) break;
            if (merged.Any(s => s.Id == search.Id) || Find(merged, search.Query) is not null) continue;
            merged.Add(search);
        }
        return new SavedSearchMerge(merged, merged.Count - saved.Count);
    }

    /// <summary>A name trimmed and cut to length; null when blank.</summary>
    public static string? CleanName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : Cut(name.Trim(), MaxNameLength);

    internal static string Cut(string text, int max) => text.Length <= max ? text : text[..max];
}
