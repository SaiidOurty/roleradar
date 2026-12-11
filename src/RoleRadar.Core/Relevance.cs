using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>UK postcode helpers. Job boards often give a postcode where a town is expected.</summary>
public static partial class UkPostcode
{
    [GeneratedRegex(@"^\s*([A-Z]{1,2}[0-9][A-Z0-9]?)\s*([0-9][A-Z]{2})\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex FullPostcode();

    /// <summary>Returns the postcode in standard form ("M16 0TT") when <paramref name="text"/> is a full UK postcode.</summary>
    public static bool TryNormalise(string? text, out string postcode)
    {
        var m = FullPostcode().Match(text ?? "");
        postcode = m.Success ? $"{m.Groups[1].Value} {m.Groups[2].Value}".ToUpperInvariant() : "";
        return m.Success;
    }
}
