namespace RoleRadar.Core;

/// <summary>
/// The skills someone has, for the "skills I have" filter (#162): names from <see cref="SkillNeeds.Vocabulary"/>, matched
/// whatever their case. Two sets with the same skills are equal, so a <see cref="RoleQuery"/> holding one compares by
/// value. Written in links as the names joined by "|" (<see cref="ToString"/>): some names contain commas.
/// </summary>
public sealed class SkillSet : IEquatable<SkillSet>
{
    public const char Separator = '|';

    private readonly SortedSet<string> _names;

    private SkillSet(IEnumerable<string> names) => _names = new SortedSet<string>(names, StringComparer.OrdinalIgnoreCase);

    /// <summary>The skills, in name order.</summary>
    public IReadOnlyCollection<string> Names => _names;

    public int Count => _names.Count;

    public bool Contains(string skill) => _names.Contains(skill);

    /// <summary>A set of these names as given (no check against the vocabulary).</summary>
    public static SkillSet Of(params IEnumerable<string> names) => new(names);

    /// <summary>
    /// Names separated by "|", each kept under its own spelling from the vocabulary; null when none is given.
    /// <paramref name="unknown"/> lists names that aren't skills Role Radar reads.
    /// </summary>
    public static SkillSet? Parse(string? text, out IReadOnlyList<string> unknown)
    {
        var given = (text ?? "").Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var known = given.Select(g => (Given: g, Name: SkillNeeds.Vocabulary.FirstOrDefault(s => s.Name.Equals(g, StringComparison.OrdinalIgnoreCase))?.Name)).ToList();
        unknown = known.Where(k => k.Name is null).Select(k => k.Given).ToList();
        var names = known.Where(k => k.Name is not null).Select(k => k.Name!).ToList();
        return names.Count == 0 ? null : new SkillSet(names);
    }

    public override string ToString() => string.Join(Separator, _names);

    public bool Equals(SkillSet? other) => other is not null && _names.SetEquals(other._names);

    public override bool Equals(object? obj) => Equals(obj as SkillSet);

    public override int GetHashCode() =>
        _names.Aggregate(0, (hash, name) => HashCode.Combine(hash, StringComparer.OrdinalIgnoreCase.GetHashCode(name)));
}
