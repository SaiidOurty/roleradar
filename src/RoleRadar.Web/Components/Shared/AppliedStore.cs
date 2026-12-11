using System.Text.Json;
using Microsoft.JSInterop;
using RoleRadar.Core;

namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// The visitor's applications, read from and written to their browser's localStorage through js/applied.js.
/// Only usable once a component has rendered interactively (JS interop isn't available while prerendering).
/// </summary>
public sealed class AppliedStore(IJSRuntime js) : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private IJSObjectReference? _module;
    private List<AppliedRole> _items = [];

    public IReadOnlyList<AppliedRole> Items => _items;

    /// <summary>False when the browser refused to store data (blocked storage or private browsing).</summary>
    public bool CanSave { get; private set; } = true;

    /// <summary>Re-reads the browser's copy, so a change made in another tab shows up.</summary>
    public async Task LoadAsync()
    {
        string json;
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/applied.js");
            json = await _module.InvokeAsync<string>("load");
        }
        catch (Exception e) when (e is JSException or JSDisconnectedException or TaskCanceledException)
        {
            return; // the browser went away or blocked the script: keep what we have
        }
        try { _items = JsonSerializer.Deserialize<List<AppliedRole>>(json, Json) ?? []; }
        catch (JsonException) { _items = []; }
    }

    public AppliedMatch? Match(RoleCluster role) => Applications.Match(role, _items);

    public Task AddAsync(RoleCluster role, string? via, DateTimeOffset at)
    {
        _items.RemoveAll(a => a.Key == role.Key);
        _items.Add(Applications.Record(role, via, at));
        return SaveAsync();
    }

    public Task AcknowledgeAsync(AppliedRole applied, RoleCluster role) => ReplaceAsync(applied, Applications.Acknowledge(applied, role));

    public Task RemoveAsync(AppliedRole applied)
    {
        _items.Remove(applied);
        return SaveAsync();
    }

    private Task ReplaceAsync(AppliedRole old, AppliedRole updated)
    {
        var i = _items.IndexOf(old);
        if (i >= 0) _items[i] = updated;
        return SaveAsync();
    }

    private async Task SaveAsync()
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/applied.js");
            CanSave = await _module.InvokeAsync<bool>("save", JsonSerializer.Serialize(_items, Json));
        }
        catch (Exception e) when (e is JSException or JSDisconnectedException or TaskCanceledException)
        {
            CanSave = false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is null) return;
        try { await _module.DisposeAsync(); }
        catch (JSDisconnectedException) { } // the circuit is already gone
    }
}
