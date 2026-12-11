using Microsoft.JSInterop;

namespace RoleRadar.Web.Components.Shared;

/// <summary>Puts text on the visitor's clipboard, through js/clipboard.js. Needs an interactive page.</summary>
public sealed class ClipboardCopy(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? _module;

    /// <summary>False when the browser refused (no permission) or went away.</summary>
    public async Task<bool> CopyAsync(string text)
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/clipboard.js");
            return await _module.InvokeAsync<bool>("copy", text);
        }
        catch (Exception e) when (e is JSException or JSDisconnectedException or TaskCanceledException)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is null) return;
        try { await _module.DisposeAsync(); }
        catch (JSDisconnectedException) { } // the circuit is already gone
    }
}
