using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// Job-board keyword search is loose: "C# developer" also returns recruitment consultants
/// and CAD technicians. The board matched the full advert, but we only keep a short
/// snippet, so we trust the match for software roles and drop the rest:
/// non-software jobs, and titles that name a different stack without mentioning .NET.
/// </summary>
public static class RelevanceFilter
{
    private static readonly HashSet<string> StackTerms = ["dotnet", "csharp", "blazor", "aspdotnet", "maui", "xamarin"];

    private static readonly HashSet<string> SoftwareRoleTerms =
        ["developer", "developers", "engineer", "engineers", "programmer", "software", "architect", "devops", "fullstack", "backend", "frontend"];

    private static readonly HashSet<string> OtherStackTerms =
        ["python", "java", "php", "ruby", "golang", "cpp", "rust", "scala", "kotlin", "swift", "nodejs", "salesforce", "sap", "abap", "cobol", "perl", "ios", "android", "flutter"];

    public static bool IsRelevant(JobListing listing)
    {
        var title = Words(listing.Title);
        if (title.Overlaps(StackTerms)) return true;
        if (!title.Overlaps(SoftwareRoleTerms)) return false;
        return !title.Overlaps(OtherStackTerms);
    }

    private static HashSet<string> Words(string text) =>
        Text.Canonicalise(text.Replace("c++", " cpp ", StringComparison.OrdinalIgnoreCase))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
}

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
