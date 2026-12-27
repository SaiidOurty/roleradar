namespace RoleRadar.Core;

/// <summary>
/// A period written on a CV ("Jan 2020 – Present"): its first and last month, and how it was written ("Mon yyyy",
/// "Month yyyy", "mm/yyyy" or "yyyy"). An open end ("Present", "now") is the month the CV was checked.
/// </summary>
public sealed record CvDateRange(DateOnly Start, DateOnly End, string Style, string Text);
