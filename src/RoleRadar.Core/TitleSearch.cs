namespace RoleRadar.Core;

/// <summary>
/// The words of a title search (round 3, PR 09). Kept apart from <see cref="Text.TitleTokens"/>, which merges
/// synonyms to group copies of one job ("C#" and ".NET", "engineer" and "developer", "software" dropped): a search for
/// "C# Software Engineer" means those words, not any .NET developer.
/// </summary>
public static class TitleSearch
{
    /// <summary>Words that say nothing on their own in a search.</summary>
    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal) { "a", "an", "and", "the", "of", "in", "for", "to", "or", "with" };

    /// <summary>The words searched for, as <see cref="Text.Canonicalise"/> spells them ("c#" is "csharp"), filler left out.</summary>
    public static IReadOnlyList<string> Words(string? search) =>
        Text.Canonicalise(search).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !Filler.Contains(w)).Distinct().ToList();

    /// <summary>
    /// Whether a title has every word (or, with <paramref name="anyWord"/>, at least one). A plural and its singular
    /// count as the same word ("engineers" finds "Engineer").
    /// </summary>
    public static bool Matches(string title, IReadOnlyList<string> words, bool anyWord = false)
    {
        if (words.Count == 0) return true;
        var have = Text.Canonicalise(title).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Singular).ToHashSet(StringComparer.Ordinal);
        return anyWord ? words.Any(w => have.Contains(Singular(w))) : words.All(w => have.Contains(Singular(w)));
    }

    /// <summary>Whether the title has the search as one phrase, whole words in order: these come first.</summary>
    public static bool HasPhrase(string title, string search) =>
        $" {Text.Canonicalise(title)} ".Contains($" {Text.Canonicalise(search)} ", StringComparison.Ordinal);

    private static string Singular(string word) => word.Length > 3 && word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) ? word[..^1] : word;
}
