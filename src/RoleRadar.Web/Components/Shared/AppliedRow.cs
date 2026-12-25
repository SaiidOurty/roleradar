using RoleRadar.Core;

namespace RoleRadar.Web.Components.Shared;

/// <summary>Where an application stands now, from the role it was matched to.</summary>
public enum AppliedStatus { NoLongerTracked, NewAdverts, StillAdvertised, LastSeen }

/// <summary>
/// One application with the role it matched in the current snapshot. The /applied table and its spreadsheet
/// download both read their wording from here, so the two always agree.
/// </summary>
public sealed record AppliedRow(AppliedRole Applied, RoleView? Role, AppliedMatch? Match, bool Live, bool Closed = false)
{
    public static AppliedRow For(AppliedRole applied, MarketSnapshot snapshot)
    {
        var role = Applications.FindRole(snapshot.Roles, applied);
        return new(applied, role, role is null ? null : Applications.Match(role.Cluster, [applied]),
            role is not null && snapshot.IsLive(role.Cluster), role is not null && snapshot.IsClosed(role.Cluster));
    }

    public AppliedStatus Status =>
        Role is null ? AppliedStatus.NoLongerTracked
        : Match?.NewAdverts.Count > 0 && Applications.HasApplied(Applied) ? AppliedStatus.NewAdverts   // only matters once applied
        : Live ? AppliedStatus.StillAdvertised
        : AppliedStatus.LastSeen;

    public string Title => Role?.Cluster.Title ?? Applied.Title;

    /// <summary>Where the application has got to (F4): Interested, Applied, Interview, Offer or Rejected.</summary>
    public ApplicationStatus Stage => Applications.StatusOf(Applied);

    public string Via => Applied.Via ?? "Not noted";

    public bool FollowUpDue(DateTimeOffset now) => Applications.FollowUpDue(Applied, UiFormat.UkDate(now));

    /// <summary>"Due 18 Dec" once the day has come, "18 Dec" before it, empty with no reminder.</summary>
    public string FollowUpText(DateTimeOffset now) => Applied.FollowUpOn is not { } on ? ""
        : FollowUpDue(now) ? $"Due {on:d MMM}" : on.ToString("d MMM");

    public string StatusText(DateTimeOffset now) => Status switch
    {
        AppliedStatus.NoLongerTracked => "No longer tracked",
        AppliedStatus.NewAdverts => $"{Match!.NewAdverts.Count} new {UiFormat.Plural(Match.NewAdverts.Count, "advert")}: {string.Join(", ", Match.NewAdvertisers)}",
        AppliedStatus.StillAdvertised => "Still advertised",
        _ when Closed => "Advert closed",
        _ => $"Last seen {UiFormat.Ago(Role!.Cluster.LastSeenAt, now)}",
    };

    /// <summary>The applications as a spreadsheet: one row each, with a link back to the role.</summary>
    public static string ToCsv(IEnumerable<AppliedRow> rows, DateTimeOffset now, Uri siteRoot) =>
        Csv.Write(rows
            .Select(r => (IReadOnlyList<string?>)
            [
                r.Title,
                r.Role is { } role ? UiFormat.Places(role) : "",
                r.Stage.ToString(),
                r.Applied.AppliedAt.ToString("yyyy-MM-dd"),
                r.Via,
                r.StatusText(now),
                r.Applied.FollowUpOn?.ToString("yyyy-MM-dd") ?? "",
                r.Applied.Notes ?? "",
                r.Role is { } linked ? new Uri(siteRoot, $"roles/{Uri.EscapeDataString(linked.Cluster.Key)}").AbsoluteUri : "",
            ])
            .Prepend(["Role", "Location", "Stage", "Applied", "Through", "Status", "Follow up", "Notes", "Link"]));
}
