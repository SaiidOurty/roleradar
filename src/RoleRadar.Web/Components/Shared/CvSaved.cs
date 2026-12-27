namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// What /cv keeps in the browser (round 3, CV5): the target and the last grade, never the CV. <see cref="Near"/> is the
/// place as it was found (a town or postcode district), never a full postcode.
/// </summary>
public sealed record CvSaved(string? Category, string? Level, string? Near, char? LastLetter, int? LastScore, DateOnly? CheckedOn);
