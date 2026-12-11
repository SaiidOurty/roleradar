using Microsoft.JSInterop;

namespace RoleRadar.Web.Components.Shared;

/// <summary>Hands text to the browser as a file download, through js/download.js. Needs an interactive page.</summary>
public sealed class FileDownload(IJSRuntime js) : IAsyncDisposable
{
    public const string Json = "application/json";
    public const string Csv = "text/csv;charset=utf-8";

    private IJSObjectReference? _module;

    /// <summary>False when the browser went away or blocked the script.</summary>
    public async Task<bool> SaveAsync(string fileName, string text, string type)
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/download.js");
            await _module.InvokeVoidAsync("download", fileName, text, type);
            return true;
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
