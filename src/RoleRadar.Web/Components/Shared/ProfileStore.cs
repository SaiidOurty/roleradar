using Microsoft.JSInterop;
using RoleRadar.Core;

namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// The visitor's match profile (F6, #36), kept in their browser's localStorage like their applications
/// (<see cref="BrowserList{T}"/>, a list of one). Read back through <see cref="MatchProfile.Clean"/>, as anyone can edit it there.
/// Only usable once a component has rendered interactively.
/// </summary>
public sealed class ProfileStore(IJSRuntime js) : IAsyncDisposable
{
    public const string Key = "roleradar.profile.v1";

    private readonly BrowserList<MatchProfile> _list = new(js, Key);

    public MatchProfile Profile { get; private set; } = new();

    public bool CanSave => _list.CanSave;

    public async Task LoadAsync()
    {
        if (await _list.LoadAsync() is { } loaded) Profile = MatchProfile.Clean(loaded.FirstOrDefault());
    }

    /// <summary>Saves the cleaned profile; an empty one is removed rather than kept.</summary>
    public Task SaveAsync(MatchProfile profile)
    {
        Profile = MatchProfile.Clean(profile);
        return _list.SaveAsync(Profile.IsEmpty ? [] : [Profile]);
    }

    public ValueTask DisposeAsync() => _list.DisposeAsync();
}
