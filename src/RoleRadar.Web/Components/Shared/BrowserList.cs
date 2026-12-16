using System.Text.Json;
using Microsoft.JSInterop;

namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// A list the visitor keeps in their browser's localStorage under one key, read and written through js/storage.js as
/// JSON. Only usable once a component has rendered interactively (JS interop isn't available while prerendering).
/// The stores for applications and saved searches build on it.
/// </summary>
public sealed class BrowserList<T>(IJSRuntime js, string key) : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private IJSObjectReference? _module;

    /// <summary>False when the browser refused to store data (blocked storage or private browsing).</summary>
    public bool CanSave { get; private set; } = true;

    /// <summary>
    /// False when the browser wouldn't promise to keep the data when it runs low on space; null until asked.
    /// Asked once, the first time a list with something in it is saved.
    /// </summary>
    public bool? Persisted { get; private set; }

    /// <summary>The browser's copy; null when it couldn't be read (keep what you have), empty when unreadable JSON.</summary>
    public async Task<List<T>?> LoadAsync()
    {
        string json;
        try
        {
            json = await (await ModuleAsync()).InvokeAsync<string>("load", key);
        }
        catch (Exception e) when (e is JSException or JSDisconnectedException or TaskCanceledException)
        {
            return null; // the browser went away or blocked the script
        }
        try { return JsonSerializer.Deserialize<List<T>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    public async Task SaveAsync(IReadOnlyList<T> items)
    {
        try
        {
            var module = await ModuleAsync();
            CanSave = await module.InvokeAsync<bool>("save", key, JsonSerializer.Serialize(items, Json));
            if (CanSave && Persisted is null && items.Count > 0) Persisted = await module.InvokeAsync<bool>("persist");
        }
        catch (Exception e) when (e is JSException or JSDisconnectedException or TaskCanceledException)
        {
            CanSave = false;
        }
    }

    // Every caller wraps this in the try/catch for JS failures, which the analyzer can't see across methods.
#pragma warning disable BL0016
    private async Task<IJSObjectReference> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/storage.js");
#pragma warning restore BL0016

    public async ValueTask DisposeAsync()
    {
        if (_module is null) return;
        try { await _module.DisposeAsync(); }
        catch (JSDisconnectedException) { } // the circuit is already gone
    }
}
