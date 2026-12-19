using Microsoft.JSInterop;
using RoleRadar.Core;

namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// The visitor's saved searches, kept in their browser's localStorage (see <see cref="BrowserList{T}"/>); the rules
/// are in <see cref="SavedSearches"/>. Only usable once a component has rendered interactively.
/// </summary>
public sealed class SavedSearchStore(IJSRuntime js) : IAsyncDisposable
{
    private readonly BrowserList<SavedSearch> _list = new(js, "roleradar.searches.v1");

    public IReadOnlyList<SavedSearch> Items { get; private set; } = [];

    /// <summary>Raised after the list is saved, so other parts of the page (the nav's "N new") can catch up.</summary>
    public event Action? Changed;

    /// <summary>False when the browser refused to store data (blocked storage or private browsing).</summary>
    public bool CanSave => _list.CanSave;

    /// <summary>
    /// Re-reads the browser's copy, so a change made in another tab shows up. A search without a category is read as
    /// the .NET search it was saved as (<see cref="SavedSearches.StateCategory"/>).
    /// </summary>
    public async Task LoadAsync() => Items = await _list.LoadAsync() is { } loaded ? SavedSearches.StateCategory(loaded) : Items;

    public SavedSearch? Find(string query) => SavedSearches.Find(Items, query);

    /// <summary>Saves a search; null when saved, otherwise why not.</summary>
    public async Task<string?> AddAsync(SavedSearch search)
    {
        await LoadAsync();
        var (searches, error) = SavedSearches.Add(Items, search);
        if (error is null) await SaveAsync(searches);
        return error;
    }

    public Task RenameAsync(string id, string name) => ChangeAsync(s => SavedSearches.Rename(s, id, name));

    public Task RemoveAsync(string id) => ChangeAsync(s => SavedSearches.Remove(s, id));

    /// <summary>Puts a removed search back where it was (an undo).</summary>
    public Task RestoreAsync(SavedSearch search, int index) =>
        ChangeAsync(s => s.Any(x => x.Id == search.Id) ? s : [.. s.Take(index), search, .. s.Skip(index)]);

    /// <summary>The search opened now (a visit, see <see cref="SavedSearch.Open"/>), saved.</summary>
    public async Task<SavedSearch> OpenAsync(SavedSearch search, DateTimeOffset now)
    {
        var opened = search.Open(now);
        await ChangeAsync(s => s.Select(x => x.Id == search.Id ? opened : x).ToList());
        return opened;
    }

    /// <summary>Adds imported searches to this browser's list and saves it.</summary>
    public async Task<SavedSearchMerge> ImportAsync(IReadOnlyList<SavedSearch> imported)
    {
        await LoadAsync();
        var merge = SavedSearches.Merge(Items, imported);
        await SaveAsync(merge.Searches);
        return merge;
    }

    private async Task ChangeAsync(Func<IReadOnlyList<SavedSearch>, IReadOnlyList<SavedSearch>> change)
    {
        await LoadAsync();   // change the latest saved copy, in case another tab changed it
        await SaveAsync(change(Items));
    }

    private async Task SaveAsync(IReadOnlyList<SavedSearch> searches)
    {
        Items = searches;
        await _list.SaveAsync(searches);
        Changed?.Invoke();
    }

    public ValueTask DisposeAsync() => _list.DisposeAsync();
}
