using Microsoft.JSInterop;

namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// The /cv target and last grade in the browser's localStorage (<see cref="BrowserList{T}"/>, a list of one). The CV
/// itself is never kept. Read back with care: anyone can edit it there.
/// </summary>
public sealed class CvStore(IJSRuntime js) : IAsyncDisposable
{
    public const string Key = "roleradar.cv.v1";
    private const int MaxText = 60;

    private readonly BrowserList<CvSaved> _list = new(js, Key);

    public async Task<CvSaved?> LoadAsync() => (await _list.LoadAsync())?.FirstOrDefault() is { } s
        ? s with { Category = Cut(s.Category), Level = Cut(s.Level), Near = Cut(s.Near), LastScore = s.LastScore is >= 0 and <= 100 ? s.LastScore : null }
        : null;

    public Task SaveAsync(CvSaved saved) => _list.SaveAsync([saved]);

    public Task ForgetAsync() => _list.SaveAsync([]);

    private static string? Cut(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Length > MaxText ? text[..MaxText] : text;

    public ValueTask DisposeAsync() => _list.DisposeAsync();
}
