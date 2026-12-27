using Microsoft.JSInterop;
using RoleRadar.Core;

namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// The visitor's applications, kept in their browser's localStorage (see <see cref="BrowserList{T}"/>).
/// Only usable once a component has rendered interactively.
/// </summary>
public sealed class AppliedStore(IJSRuntime js) : IAsyncDisposable
{
    private readonly BrowserList<AppliedRole> _list = new(js, "roleradar.applied.v1");
    private List<AppliedRole> _items = [];

    public IReadOnlyList<AppliedRole> Items => _items;

    /// <summary>False when the browser refused to store data (blocked storage or private browsing).</summary>
    public bool CanSave => _list.CanSave;

    /// <summary>False when the browser wouldn't promise to keep the list when it runs low on space; null until asked.</summary>
    public bool? Persisted => _list.Persisted;

    /// <summary>Re-reads the browser's copy, so a change made in another tab shows up.</summary>
    public async Task LoadAsync() => _items = await _list.LoadAsync() ?? _items;

    public AppliedMatch? Match(RoleCluster role) => Applications.Match(role, _items);

    /// <summary>Marks the role as applied; a role saved as Interested moves on to Applied, keeping its history and notes.</summary>
    /// <param name="cvGrade">The grade of a recent CV check (round 3, CV7), kept so the person can later say whether they got an interview.</param>
    public Task AddAsync(RoleCluster role, string? via, DateTimeOffset at, char? cvGrade = null)
    {
        if (Match(role)?.Applied is { } saved && Applications.StatusOf(saved) == ApplicationStatus.Interested)
            return ReplaceAsync(saved, Applications.Move(saved, ApplicationStatus.Applied, at) with { Via = string.IsNullOrWhiteSpace(via) ? null : via.Trim(), CvGrade = cvGrade });
        _items.RemoveAll(a => a.Key == role.Key);
        _items.Add(Applications.Record(role, via, at) with { CvGrade = cvGrade });
        return SaveAsync();
    }

    /// <summary>Saves the role as Interested, before applying (F4).</summary>
    public Task InterestedAsync(RoleCluster role, DateTimeOffset at)
    {
        _items.RemoveAll(a => a.Key == role.Key);
        _items.Add(Applications.Interested(role, at));
        return SaveAsync();
    }

    public Task MoveAsync(AppliedRole applied, ApplicationStatus status, DateTimeOffset at) => ReplaceAsync(applied, Applications.Move(applied, status, at));

    /// <summary>The optional answer to "did you get an interview?" after a CV check; null clears it.</summary>
    public Task InterviewAsync(AppliedRole applied, bool? got) => ReplaceAsync(applied, applied with { GotInterview = got });

    public Task NoteAsync(AppliedRole applied, string? text) => ReplaceAsync(applied, Applications.Note(applied, text));

    /// <summary>Sets the day they applied (round 3, PR 08); <paramref name="role"/> is null when it's no longer tracked.</summary>
    public Task AppliedOnAsync(AppliedRole applied, DateOnly on, RoleCluster? role, DateOnly today) =>
        ReplaceAsync(applied, Applications.AppliedOn(applied, on, role, today));

    public Task FollowUpAsync(AppliedRole applied, DateOnly? on) => ReplaceAsync(applied, Applications.FollowUp(applied, on));

    public Task AcknowledgeAsync(AppliedRole applied, RoleCluster role) => ReplaceAsync(applied, Applications.Acknowledge(applied, role));

    public Task RemoveAsync(AppliedRole applied)
    {
        _items.Remove(applied);
        return SaveAsync();
    }

    /// <summary>Adds imported applications to this browser's list and saves it.</summary>
    public async Task<AppliedMerge> ImportAsync(IReadOnlyList<AppliedRole> imported)
    {
        await LoadAsync();   // merge into the latest saved copy, in case another tab changed it
        var merge = Applications.Merge(_items, imported);
        _items = merge.Applications.ToList();
        await SaveAsync();
        return merge;
    }

    private Task ReplaceAsync(AppliedRole old, AppliedRole updated)
    {
        var i = _items.IndexOf(old);
        if (i >= 0) _items[i] = updated;
        return SaveAsync();
    }

    private Task SaveAsync() => _list.SaveAsync(_items);

    public ValueTask DisposeAsync() => _list.DisposeAsync();
}
