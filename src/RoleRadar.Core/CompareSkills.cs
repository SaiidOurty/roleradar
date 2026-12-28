namespace RoleRadar.Core;

/// <summary>
/// The skills a comparison shows for one role (round 4, PR 04): the essential skills its full adverts ask for, or, when
/// none are known, the few found in its title and snippet, marked <see cref="FromTitle"/> so they aren't read as the
/// advert's own list.
/// </summary>
public sealed record CompareSkills(IReadOnlyList<string> Skills, bool FromTitle);
