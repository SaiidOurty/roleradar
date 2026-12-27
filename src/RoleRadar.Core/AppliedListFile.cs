using System.Text.Json;
using System.Text.Json.Serialization;

namespace RoleRadar.Core;

/// <summary>What an import found: the applications and saved searches, or why the file can't be used.</summary>
public sealed record AppliedListRead(IReadOnlyList<AppliedRole> Applications, string? Error, IReadOnlyList<SavedSearch>? SavedSearches = null)
{
    /// <summary>Saved searches in the file; none in files from before they existed.</summary>
    public IReadOnlyList<SavedSearch> Searches => SavedSearches ?? [];

    public static AppliedListRead Failed(string error) => new([], error);
}

/// <summary>
/// The file a visitor downloads to move their applications and saved searches to another browser, and reads back there.
/// Saved searches are an optional section: files from before them still import.
/// An imported file is untrusted: anyone can edit it, so it is size-limited and every field is checked.
/// </summary>
public static class AppliedListFile
{
    public const string Format = "roleradar.applied";
    /// <summary>2 added statuses, history and notes (F4); version 1 files read as Applied.</summary>
    public const int Version = 2;

    /// <summary>Largest file accepted, in bytes: thousands of applications fit well inside it.</summary>
    public const int MaxBytes = 1_000_000;

    public const int MaxApplications = 2_000;
    private const int MaxAdverts = 200, MaxKeyLength = 200, MaxTitleLength = 300, MaxViaLength = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private sealed record FileBody(string? Format, int Version, DateTimeOffset ExportedAt, List<AppliedRole?>? Applications,
        List<SavedSearch?>? Searches = null);

    public static string Serialize(IReadOnlyList<AppliedRole> applications, DateTimeOffset now, IReadOnlyList<SavedSearch>? searches = null) =>
        JsonSerializer.Serialize(new FileBody(Format, Version, now, applications.Cast<AppliedRole?>().ToList(),
            searches?.Cast<SavedSearch?>().ToList()), Json);

    /// <summary>
    /// Reads an exported file. Entries with a missing key or title are skipped rather than failing the whole file;
    /// over-long text is cut to length. Anything that isn't a Role Radar export is refused.
    /// </summary>
    public static AppliedListRead Parse(string json)
    {
        FileBody? body;
        try { body = JsonSerializer.Deserialize<FileBody>(json, Json); }
        catch (JsonException) { return AppliedListRead.Failed("That file isn't a Role Radar applications list."); }

        if (body is null || body.Format != Format || body.Applications is null)
            return AppliedListRead.Failed("That file isn't a Role Radar applications list.");
        if (body.Version > Version)
            return AppliedListRead.Failed("That list was saved by a newer version of Role Radar. Reload the page and try again.");
        if (body.Applications.Count > MaxApplications)
            return AppliedListRead.Failed($"That list has more than {MaxApplications:N0} applications, which is more than Role Radar can import.");

        var applications = body.Applications
            .Where(a => a is not null && !string.IsNullOrWhiteSpace(a.Key) && !string.IsNullOrWhiteSpace(a.Title))
            .Select(a => new AppliedRole(
                Cut(a!.Key, MaxKeyLength),
                Cut(a.Title, MaxTitleLength),
                (a.Adverts ?? []).Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => Cut(k, MaxKeyLength)).Distinct(StringComparer.Ordinal).Take(MaxAdverts).ToList(),
                string.IsNullOrWhiteSpace(a.Via) ? null : Cut(a.Via.Trim(), MaxViaLength),
                a.AppliedAt,
                a.FollowUpOn,
                a.Status,
                a.History is { Count: > 0 } h ? h.Where(s => s is not null).OrderBy(s => s.At).TakeLast(Applications.MaxHistory).ToList() : null,
                Applications.CleanNote(a.Notes),
                Applications.CleanGrade(a.CvGrade),
                Applications.CleanGrade(a.CvGrade) is null ? null : a.GotInterview))
            .ToList();
        var searches = (body.Searches ?? [])
            .Where(s => s is not null && !string.IsNullOrWhiteSpace(s.Id) && SavedSearches.CleanName(s.Name) is not null && !string.IsNullOrWhiteSpace(s.Query))
            .Take(SavedSearches.MaxSearches)
            .Select(s => s! with
            {
                Id = Cut(s.Id.Trim(), SavedSearches.MaxIdLength),
                Name = SavedSearches.CleanName(s.Name)!,
                Query = Cut(s.Query.Trim(), SavedSearches.MaxQueryLength),
            })
            .ToList();
        return new AppliedListRead(applications, null, searches);
    }

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..max];
}
