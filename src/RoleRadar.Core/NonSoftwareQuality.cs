using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// Tells factory and lab quality jobs from software testing (fix prompt round 2, PR 5). "QA Engineer", "Quality
/// Engineer" and "Test Engineer" are as often about inspecting busbars, aircraft parts or circuit boards as about
/// testing software: on 25 Dec 2026 reed-57703053 (busbar manufacturer), reed-57667839 (aerospace, Part 21J) and
/// reed-57648103 (manufacturing) sat in QA &amp; testing. Such an advert is left out like any other non-software job.
/// <para>
/// A title that names software testing ("SDET", "Software QA", "Automation Tester", "Playwright") always stays. Otherwise
/// the title and Reed's snippet decide: wording from manufacturing, aerospace, electronics or other physical quality work
/// with no software wording at all means it isn't a software job. With neither, it stays: an unknown is kept, not guessed.
/// </para>
/// </summary>
public static partial class NonSoftwareQuality
{
    /// <summary>True when a QA or testing advert is about physical products, not software.</summary>
    public static bool Is(string title, string description)
    {
        if (SoftwareInTitle().IsMatch(title)) return false;
        var text = title + " \n " + description;
        return PhysicalWork().IsMatch(text) && !SoftwareWork().IsMatch(text);
    }

    // Titles that can only be software testing.
    [GeneratedRegex(@"\b(software|sdet|automation|automated|selenium|playwright|cypress|appium|web|apps?|mobile|api|game|games|data|cloud|devops|salesforce|sap|servicenow|dynamics|uat|digital|qet|front ?end|back ?end|full ?stack|developer)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SoftwareInTitle();

    // Wording only a software job uses. Plain "data" is left out: "the booming data centre sector" sells busbars.
    [GeneratedRegex(@"\b(software|sdet|test automation|automated test(s|ing)?|automation (test|framework|engineer|tester)|selenium|playwright|cypress|appium|postman|jmeter|apis?\b|rest(ful)?\b|web\b|websites?|apps?\b|mobile app|saas|fintech|agile|scrum|sprints?|jira|ci ?/ ?cd|devops|cloud|java\b|python|c#|\.net\b|javascript|typescript|sql\b|code\b|coding|codebase|developers?\b|user acceptance|uat\b|istqb|test cases|regression test(s|ing)?|front ?end|back ?end|full ?stack|microservices|salesforce|servicenow|firmware|embedded software|data (engineer|quality|test|pipeline|warehouse)s?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SoftwareWork();

    // Physical quality and test work: factories, aircraft, electronics, medical devices, building and the standards they use.
    [GeneratedRegex(@"\b(manufactur\w*|production|factory|plant\b|assembly|machin(ing|ed|ist)|precision engineering|fabricat\w*|welding|castings?|forgings?|aerospace|aviation|aircraft|airworthiness|part 21\w*|flight test|automotive|vehicles?\b|rail\b|marine|defence equipment|medical devices?|pharmaceutical|gmp\b|food\b|electronics|electrical|mechanical|mechatronics|pcbs?|circuit boards?|switchgear|busbars?|solar|pv\b|batter(y|ies)|hardware|components?\b|materials|metrology|cmm\b|calibration|inspection|non-?conformance|ncrs?\b|supplier quality|ppap|apqp|fmea|8d\b|root cause|six sigma|lean\b|iso ?9001|as ?9100|iatf|16949|iso ?13485|qa ?/ ?qc|quality control|construction|civil engineering)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PhysicalWork();
}
