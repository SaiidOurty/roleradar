using Microsoft.JSInterop;

namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// Writes a first-party cookie from the browser (js/cookie.js): Path=/, SameSite=Lax, Secure on https. For page
/// settings the server should see on the next load (<see cref="RoleSort"/>); never for anything personal.
/// </summary>
public sealed class BrowserCookie(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? _module;

    /// <summary>Sets the cookie; false when the browser refused (blocked cookies) or the page has gone.</summary>
    public async Task<bool> SetAsync(string name, string value, TimeSpan lifetime)
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/cookie.js");
            return await _module.InvokeAsync<bool>("set", name, value, (long)lifetime.TotalSeconds);
        }
        catch (JSException) { return false; }
        catch (JSDisconnectedException) { return false; }
    }

    public async ValueTask DisposeAsync()
    {
        try { if (_module is not null) await _module.DisposeAsync(); }
        catch (JSDisconnectedException) { }
    }
}
