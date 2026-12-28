namespace RoleRadar.Core;

/// <summary>
/// How many live roles a town had on a day (round 4, PR 07b), stored so a /jobs/in page is offered to search engines only
/// after <see cref="JobPages.SettleDays"/> days at <see cref="JobPages.MinimumRoles"/> or more. A town with no live roles
/// that day has no row; a day with any row counts as recorded, so its missing towns count as none.
/// </summary>
public sealed class TownDay
{
    public DateOnly Day { get; set; }

    /// <summary>The town's <see cref="JobTown.Slug"/>.</summary>
    public string Town { get; set; } = "";

    public int LiveRoles { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
