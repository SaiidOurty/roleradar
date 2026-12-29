namespace RoleRadar.Core;

/// <summary>
/// A period written on a CV ("Jan 2020 – Present"): its first and last month, and how it was written ("Mon yyyy",
/// "Month yyyy", "Mon yy", "mm/yyyy", "mm.yyyy", "mm/yy" or "yyyy"; "Mon/Month" for May, June and July, which fit either).
/// <see cref="Styles"/> holds each written date's style, for the consistency check. An open end ("Present", "now") is
/// the month the CV was checked, and <see cref="Ongoing"/> says so.
/// </summary>
public sealed record CvDateRange(DateOnly Start, DateOnly End, string Style, string Text, IReadOnlyList<string> Styles, bool Ongoing);
