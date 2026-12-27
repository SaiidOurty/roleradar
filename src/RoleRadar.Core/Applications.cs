namespace RoleRadar.Core;

/// <summary>
/// A role on the visitor's tracker: one they applied to, or (F4) saved as Interested first. Kept only in their own
/// browser, never on the server. <paramref name="Adverts"/> holds the source keys of every advert the role had when it
/// was added, so adverts that join it later can be told apart. <paramref name="FollowUpOn"/> is the day to chase it, if any.
/// <paramref name="AppliedAt"/> is when they applied, or when they saved it while only Interested.
/// <paramref name="Status"/>, <paramref name="History"/> and <paramref name="Notes"/> came with F4: lists saved before
/// them have none, and read as Applied with one step on <paramref name="AppliedAt"/> (<see cref="Applications.StatusOf"/>).
/// </summary>
public sealed record AppliedRole(string Key, string Title, IReadOnlyList<string> Adverts, string? Via, DateTimeOffset AppliedAt,
    DateOnly? FollowUpOn = null, ApplicationStatus? Status = null, IReadOnlyList<StatusChange>? History = null, string? Notes = null,
    char? CvGrade = null, bool? GotInterview = null);

/// <summary>An application matched to a role, with the adverts for that role that appeared after it.</summary>
public sealed record AppliedMatch(AppliedRole Applied, IReadOnlyList<JobListing> NewAdverts)
{
    /// <summary>Advertisers behind the new adverts, one name each.</summary>
    public IReadOnlyList<string> NewAdvertisers =>
        NewAdverts.Where(l => l.Company.Length > 0).DistinctBy(l => Text.PosterKey(l.Company)).Select(l => l.Company).ToList();
}

/// <summary>The result of importing applications: the combined list and how many were new or changed.</summary>
public sealed record AppliedMerge(IReadOnlyList<AppliedRole> Applications, int Added, int Updated);

public static class Applications
{
    /// <summary>Days after applying that a follow-up is first suggested; the visitor can change or clear it.</summary>
    public const int FollowUpAfterDays = 7;

    /// <summary>Longest note kept, and most history steps kept (the latest), so a list stays small in the browser.</summary>
    public const int MaxNoteLength = 2_000, MaxHistory = 50;

    /// <summary>
    /// A CV check (round 3, CV7) counts for an application made within this many days of it: the grade is kept with the
    /// application so the person can later say whether they got an interview.
    /// </summary>
    public const int CvCheckCountsForDays = 30;

    /// <summary>The grade to keep with an application made on <paramref name="today"/>, or null when the last check is too old or unknown.</summary>
    public static char? CvGradeFor(char? lastGrade, DateOnly? checkedOn, DateOnly today) =>
        lastGrade is { } g && CleanGrade(g) is { } clean && checkedOn is { } on && on <= today && today.DayNumber - on.DayNumber <= CvCheckCountsForDays ? clean : null;

    /// <summary>A CV grade read back from the browser or a file: A to E, otherwise none.</summary>
    public static char? CleanGrade(char? grade) => grade is { } g && char.ToUpperInvariant(g) is var u and >= 'A' and <= 'E' ? u : null;

    /// <summary>The status, Applied for lists saved before statuses existed.</summary>
    public static ApplicationStatus StatusOf(AppliedRole a) => a.Status ?? ApplicationStatus.Applied;

    /// <summary>The dated steps, oldest first; one step on the day it was added for lists saved before history existed.</summary>
    public static IReadOnlyList<StatusChange> HistoryOf(AppliedRole a) =>
        a.History is { Count: > 0 } h ? h : [new(StatusOf(a), a.AppliedAt)];

    /// <summary>Not yet closed by an offer or a rejection.</summary>
    public static bool IsActive(AppliedRole a) => StatusOf(a) is not (ApplicationStatus.Offer or ApplicationStatus.Rejected);

    /// <summary>Has actually been applied to: everything but Interested. Hiding applied roles leaves Interested ones in view.</summary>
    public static bool HasApplied(AppliedRole a) => StatusOf(a) != ApplicationStatus.Interested;

    /// <summary>Saving a role before applying: no follow-up until they do.</summary>
    public static AppliedRole Interested(RoleCluster role, DateTimeOffset at) =>
        new(role.Key, role.Title, AdvertKeys(role), null, at, null, ApplicationStatus.Interested, [new(ApplicationStatus.Interested, at)]);

    /// <summary>
    /// Moving to another status, dated. Applying after interest dates the application then and suggests a follow-up a
    /// week on; an offer or a rejection closes it, so its follow-up goes. The same status again changes nothing.
    /// </summary>
    public static AppliedRole Move(AppliedRole a, ApplicationStatus status, DateTimeOffset at)
    {
        var from = StatusOf(a);
        if (from == status) return a;
        var moved = a with { Status = status, History = HistoryOf(a).Append(new(status, at)).TakeLast(MaxHistory).ToList() };
        if (from == ApplicationStatus.Interested && status == ApplicationStatus.Applied)
            moved = moved with { AppliedAt = at, FollowUpOn = FirstFollowUp(at) };
        return IsActive(moved) ? moved : moved with { FollowUpOn = null };
    }

    /// <summary>The application with this note: trimmed, cut to <see cref="MaxNoteLength"/>, none when blank.</summary>
    public static AppliedRole Note(AppliedRole a, string? text) => a with { Notes = CleanNote(text) };

    public static string? CleanNote(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim() is var t && t.Length > MaxNoteLength ? t[..MaxNoteLength] : text.Trim();

    /// <summary>Counts at every status in journey order, and the follow-ups due among active applications.</summary>
    public static TrackerOverview Overview(IReadOnlyList<AppliedRole> applied, DateOnly today) => new(
        Enum.GetValues<ApplicationStatus>().Select(s => (s, applied.Count(a => StatusOf(a) == s))).ToList(),
        applied.Where(a => FollowUpDue(a, today)).OrderBy(a => a.FollowUpOn).ToList());

    /// <summary>
    /// Recording an application: the role's key and title, every advert it has now, who it went through, and a
    /// reminder to follow up a week later.
    /// </summary>
    public static AppliedRole Record(RoleCluster role, string? via, DateTimeOffset at) =>
        new(role.Key, role.Title, AdvertKeys(role), string.IsNullOrWhiteSpace(via) ? null : via.Trim(), at, FirstFollowUp(at));

    private static DateOnly FirstFollowUp(DateTimeOffset at) => DateOnly.FromDateTime(at.UtcDateTime).AddDays(FollowUpAfterDays);

    /// <summary>
    /// The day someone says they applied (round 3, PR 08: applied on 25 Dec, marked on 26 Dec). Stored at noon UTC so
    /// it reads as that day in the UK. The dated "Applied" step moves with it, a follow-up still on its suggested day
    /// moves too (one set by hand stays), and when the role is known the adverts posted after that day count as new.
    /// A day in the future, or on an application not yet made, changes nothing.
    /// </summary>
    public static AppliedRole AppliedOn(AppliedRole a, DateOnly on, RoleCluster? role, DateOnly today)
    {
        if (on > today || !HasApplied(a)) return a;
        var at = new DateTimeOffset(on.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
        var history = HistoryOf(a).ToList();
        var step = history.FindIndex(s => s.Status == ApplicationStatus.Applied);
        if (step >= 0) history[step] = history[step] with { At = at };
        var adverts = role is null ? a.Adverts
            : a.Adverts.Except(role.Listings.Where(l => AdvertDay(l) > on).Select(l => l.SourceKey), StringComparer.Ordinal)
                .Union(role.Listings.Where(l => AdvertDay(l) <= on).Select(l => l.SourceKey), StringComparer.Ordinal).ToList();
        return a with
        {
            AppliedAt = at,
            History = history.OrderBy(s => s.At).ToList(),
            FollowUpOn = a.FollowUpOn == FirstFollowUp(a.AppliedAt) ? FirstFollowUp(at) : a.FollowUpOn,
            Adverts = adverts,
        };
    }

    /// <summary>The day an advert went up.</summary>
    private static DateOnly AdvertDay(JobListing l) => DateOnly.FromDateTime(l.AdvertisedFrom.UtcDateTime);

    /// <summary>The application with a new follow-up day, or none.</summary>
    public static AppliedRole FollowUp(AppliedRole applied, DateOnly? on) => applied with { FollowUpOn = on };

    /// <summary>The follow-up day has come, on an application still open.</summary>
    public static bool FollowUpDue(AppliedRole applied, DateOnly today) => IsActive(applied) && applied.FollowUpOn is { } on && on <= today;

    /// <summary>
    /// The application for this role, if there is one: same role key, or failing that any advert in common.
    /// Matching on adverts keeps an application attached when a role's key changes, which happens if an
    /// older advert for the same job is found later and becomes the role's first.
    /// </summary>
    public static AppliedMatch? Match(RoleCluster role, IReadOnlyList<AppliedRole> applied)
    {
        if (applied.Count == 0) return null;
        var adverts = AdvertKeys(role).ToHashSet(StringComparer.Ordinal);
        var match = applied.FirstOrDefault(a => a.Key == role.Key) ?? applied.FirstOrDefault(a => a.Adverts.Any(adverts.Contains));
        if (match is null) return null;
        var known = match.Adverts.ToHashSet(StringComparer.Ordinal);
        var fresh = role.Listings.DistinctBy(l => l.SourceKey).Where(l => !known.Contains(l.SourceKey))
            .OrderBy(l => l.AdvertisedFrom).ToList();
        return new AppliedMatch(match, fresh);
    }

    /// <summary>
    /// The tracked role an application is for: its key; failing that the role holding the advert the key names (the
    /// role's first when applying, so after a role splits this is the part it started from); failing that the role
    /// sharing the most adverts it was made through. Null when the role is no longer tracked.
    /// </summary>
    public static RoleView? FindRole(IReadOnlyList<RoleView> roles, AppliedRole applied) =>
        roles.FirstOrDefault(r => r.Cluster.Key == applied.Key)
        ?? roles.FirstOrDefault(r => r.Cluster.Holds(applied.Key))
        ?? roles.Select(r => (Role: r, Shared: r.Cluster.Listings.Count(l => applied.Adverts.Contains(l.SourceKey))))
            .Where(x => x.Shared > 0).OrderByDescending(x => x.Shared).Select(x => x.Role).FirstOrDefault();

    /// <summary>The application with the role's current adverts marked as seen, so the "new adverts" warning clears.</summary>
    public static AppliedRole Acknowledge(AppliedRole applied, RoleCluster role) =>
        applied with { Adverts = applied.Adverts.Union(AdvertKeys(role), StringComparer.Ordinal).ToList() };

    /// <summary>
    /// Adds imported applications to the ones already saved, so importing never loses anything. The same role in both
    /// is one application: every advert either knew of, the earlier date, who it went through and the note already saved
    /// here if it has them, every dated step either recorded, and the status of the latest step.
    /// </summary>
    public static AppliedMerge Merge(IReadOnlyList<AppliedRole> saved, IReadOnlyList<AppliedRole> imported)
    {
        var merged = saved.ToList();
        int added = 0, updated = 0;
        foreach (var incoming in imported)
        {
            var i = merged.FindIndex(a => a.Key == incoming.Key);
            if (i < 0)
            {
                merged.Add(incoming);
                added++;
                continue;
            }
            var current = merged[i];
            var history = HistoryOf(current).Union(HistoryOf(incoming)).OrderBy(s => s.At).TakeLast(MaxHistory).ToList();
            var combined = current with
            {
                Adverts = current.Adverts.Union(incoming.Adverts, StringComparer.Ordinal).ToList(),
                Via = current.Via ?? incoming.Via,
                FollowUpOn = current.FollowUpOn ?? incoming.FollowUpOn,
                AppliedAt = current.AppliedAt <= incoming.AppliedAt ? current.AppliedAt : incoming.AppliedAt,
                Notes = current.Notes ?? incoming.Notes,
                History = history,
                Status = history[^1].Status,
            };
            if (!IsActive(combined)) combined = combined with { FollowUpOn = null };
            if (combined.Adverts.Count != current.Adverts.Count || combined.Via != current.Via || combined.FollowUpOn != current.FollowUpOn
                || combined.AppliedAt != current.AppliedAt || combined.Notes != current.Notes || StatusOf(combined) != StatusOf(current)
                || !history.SequenceEqual(HistoryOf(current)))
            {
                merged[i] = combined;
                updated++;
            }
        }
        return new AppliedMerge(merged, added, updated);
    }

    private static List<string> AdvertKeys(RoleCluster role) => role.Listings.Select(l => l.SourceKey).Distinct(StringComparer.Ordinal).ToList();
}
