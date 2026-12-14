using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// What a visitor typed to say where they are, read without any lookup: a postcode district ("CB2"), a place name
/// ("Cambridge"), or a place name with its area ("Newport, Isle of Wight", the form choices and links use).
/// <para>
/// A full postcode ("CB2 1TN") is cut to its district right here and the rest is dropped, so it never reaches a lookup,
/// a log, a link or the database. <see cref="WasFullPostcode"/> records only that it happened.
/// </para>
/// </summary>
public sealed partial record VisitorPlaceInput
{
    /// <summary>Longer than this is not a place: refused before anything else.</summary>
    public const int MaxLength = 60;

    private VisitorPlaceInput() { }

    /// <summary>The postcode district ("CB2"), when the input was one or a full postcode; otherwise null.</summary>
    public string? District { get; private init; }

    /// <summary>The place name, as typed but tidied ("St Albans"), when the input was a name; otherwise null.</summary>
    public string? Name { get; private init; }

    /// <summary>The area after a comma ("Isle of Wight" in "Newport, Isle of Wight"), if any.</summary>
    public string? Area { get; private init; }

    /// <summary>The visitor typed a whole postcode, now cut to <see cref="District"/>.</summary>
    public bool WasFullPostcode { get; private init; }

    /// <summary>Reads the input, or says why it can't be used (empty, too long, no letters).</summary>
    public static (VisitorPlaceInput? Input, VisitorLookup? Problem) Parse(string? text)
    {
        var trimmed = Spaces().Replace(text ?? "", " ").Trim();
        if (trimmed.Length == 0) return (null, VisitorLookup.Invalid(VisitorLookup.EnterAPlace));
        if (trimmed.Length > MaxLength) return (null, VisitorLookup.Invalid(VisitorLookup.TooLong));

        var compact = trimmed.Replace(" ", "").ToUpperInvariant();
        if (FullPostcode().IsMatch(compact)) return (new() { District = compact[..^3], WasFullPostcode = true }, null);
        if (PostcodeDistrict().IsMatch(compact)) return (new() { District = compact }, null);
        if (!trimmed.Any(char.IsLetter)) return (null, VisitorLookup.Invalid(VisitorLookup.EnterAPlace));

        var comma = trimmed.LastIndexOf(',');
        var (name, area) = comma >= 0 ? (trimmed[..comma].Trim(), trimmed[(comma + 1)..].Trim()) : (trimmed, "");
        if (!name.Any(char.IsLetter)) return (null, VisitorLookup.Invalid(VisitorLookup.EnterAPlace));
        return (new() { Name = name, Area = area.Any(char.IsLetter) ? area : null }, null);
    }

    // The UK postcode format, without spaces: outward code (area letters, district digit, optional letter or digit),
    // then the inward code (a digit and two letters).
    [GeneratedRegex("^[A-Z]{1,2}[0-9][A-Z0-9]?[0-9][A-Z]{2}$")]
    private static partial Regex FullPostcode();

    [GeneratedRegex("^[A-Z]{1,2}[0-9][A-Z0-9]?$")]
    private static partial Regex PostcodeDistrict();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
