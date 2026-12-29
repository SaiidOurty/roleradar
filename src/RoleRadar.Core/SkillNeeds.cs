using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>How an advert asks for a skill.</summary>
public enum SkillNeed { Essential, NiceToHave }

/// <summary>One skill an advert asks for, and how.</summary>
public sealed record SkillAsk(string Skill, SkillNeed Need);

/// <summary>The skills a role's adverts call essential, and those they only call nice to have.</summary>
public sealed record RoleSkills(IReadOnlyList<string> Essential, IReadOnlyList<string> NiceToHave)
{
    public static readonly RoleSkills None = new([], []);

    public bool Any => Essential.Count + NiceToHave.Count > 0;

    /// <summary>Whether the adverts name the skill at all, essential or nice to have.</summary>
    public bool Names(string skill) => Essential.Contains(skill) || NiceToHave.Contains(skill);
}

/// <summary>
/// Which skills an advert says are essential and which are nice to have (#162), read once from the full advert text
/// when its details are fetched (see <see cref="AdvertText"/>); only the result is kept.
/// <para>
/// Adverts group requirements under headings ("Essential requirements:", "You'll need:", "Key skills required") and
/// extras under others ("Desirable:", "Non-essential", "Nice to have"), or say it on the line ("would be highly
/// advantageous", "must have"). A section about the company, the duties or the package counts for nothing, so a skill
/// only mentioned there is neither. A line that says a skill isn't needed ("isn't required") is skipped.
/// </para>
/// </summary>
public static partial class SkillNeeds
{
    private const int HeadingWords = 8;

    /// <summary>The most characters <see cref="Store"/> returns: the database column's size.</summary>
    public const int MaxStored = 1000;

    // Declared before Vocabulary, which reads them while the class starts.
    private static readonly Dictionary<string, string> Stricter = new()
    {
        ["Go"] = @"\bgolang\b|\bgo (?:developer|engineer|programming|language)\b",
        ["Power Automate"] = @"power automate",
        ["Kafka / streaming"] = @"\bkafka\b|\bkinesis\b",
        ["Jetpack Compose"] = @"jetpack compose",
        ["Spring / Spring Boot"] = @"\bspring boot\b|\bspring (?:framework|mvc|cloud|data|security)\b",
    };

    /// <summary>
    /// The skills to look for: every category's skills, with stricter patterns where the shared one also matches
    /// everyday words in a requirements list ("go the extra mile", "Salesforce Flow", "compose a report").
    /// </summary>
    public static readonly IReadOnlyList<Skill> Vocabulary = Categories.AllSkills
        .Select(s => Stricter.TryGetValue(s.Name, out var p) ? s with { Pattern = Pattern(p) } : s)
        .ToList();

    /// <summary>
    /// Skills no longer read, still stored on adverts read before: security clearance is a requirement
    /// (<see cref="HardRequirements"/>), not a skill (round 4, PR 11).
    /// </summary>
    public static readonly IReadOnlySet<string> Retired = new HashSet<string>(StringComparer.Ordinal) { "Security clearance" };

    private enum Section { None, Essential, NiceToHave }

    /// <summary>The skills the advert asks for; a skill asked for as essential anywhere is essential.</summary>
    public static IReadOnlyList<SkillAsk> Read(string? text)
    {
        var found = new Dictionary<string, SkillNeed>();
        var section = Section.None;
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim().Replace('\u2019', '\'');
            if (line.Length == 0) continue;
            if ((IsHeading(line) ? line : Label(line)) is { } heading && HeadingSection(heading) is { } next) section = next;
            if (Negated().IsMatch(line)) continue;
            var need = LineNeed(line) ?? section switch
            {
                Section.Essential => SkillNeed.Essential,
                Section.NiceToHave => SkillNeed.NiceToHave,
                _ => (SkillNeed?)null,
            };
            if (need is not { } n) continue;
            foreach (var skill in SkillsIn(line))
                found[skill] = found.TryGetValue(skill, out var had) && had == SkillNeed.Essential ? had : n;
        }
        return found.Select(x => new SkillAsk(x.Key, x.Value)).OrderBy(x => x.Skill, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// For storage: "+C#;~Azure", essential first, then by name, at most <see cref="MaxStored"/> characters (whole codes are
    /// dropped from the end, so nice-to-have ones go first). Empty means the advert was read and asks for no known skill.
    /// </summary>
    public static string Store(IEnumerable<SkillAsk> asks)
    {
        var codes = asks.OrderBy(a => a.Need).ThenBy(a => a.Skill, StringComparer.Ordinal)
            .Select(a => (a.Need == SkillNeed.Essential ? "+" : "~") + a.Skill).ToList();
        while (codes.Sum(c => c.Length) + codes.Count - 1 > MaxStored) codes.RemoveAt(codes.Count - 1);
        return string.Join(';', codes);
    }

    /// <summary>Stored codes back as asks; null (not read yet) and empty give none.</summary>
    public static IReadOnlyList<SkillAsk> Parse(string? stored) =>
        string.IsNullOrEmpty(stored)
            ? []
            : stored.Split(';', StringSplitOptions.RemoveEmptyEntries)
                // Not skills taken off the list (round 4, PR 11): an advert read before then still has them stored.
                .Where(c => c.Length > 1 && c[0] is '+' or '~' && !Retired.Contains(c[1..]))
                .Select(c => new SkillAsk(c[1..], c[0] == '+' ? SkillNeed.Essential : SkillNeed.NiceToHave))
                .ToList();

    /// <summary>
    /// A role's skills from all its adverts: essential when any advert says so, otherwise nice to have. Most-asked first,
    /// then by name.
    /// </summary>
    /// <summary>
    /// Whether any of the role's adverts has been read for skills (round 4, PR 04). A read advert may name none: that is
    /// "read, none named", not "not read".
    /// </summary>
    public static bool IsRead(RoleCluster role) => role.Listings.Any(IsRead);

    /// <summary>Whether this advert has been read for skills.</summary>
    public static bool IsRead(JobListing listing) => listing.SkillNeeds is not null;

    /// <summary>Whether this advert names the skill, essential or nice to have.</summary>
    public static bool Names(JobListing listing, string skill) => Parse(listing.SkillNeeds).Any(a => a.Skill == skill);

    public static RoleSkills For(RoleCluster role)
    {
        var asks = role.Listings.SelectMany(l => Parse(l.SkillNeeds)).ToList();
        if (asks.Count == 0) return RoleSkills.None;
        var essential = Ranked(asks.Where(a => a.Need == SkillNeed.Essential));
        var nice = Ranked(asks.Where(a => a.Need == SkillNeed.NiceToHave)).Except(essential).ToList();
        return new RoleSkills(essential, nice);
    }

    /// <summary>
    /// The skills these roles' adverts call essential, most-asked first (then by name), at most <paramref name="max"/>:
    /// what the role list offers in its "skills I have" filter.
    /// </summary>
    public static IReadOnlyList<string> MostAskedEssential(IEnumerable<RoleView> roles, int max) =>
        roles.SelectMany(r => For(r.Cluster).Essential).GroupBy(s => s)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Take(max).Select(g => g.Key).ToList();

    private static List<string> Ranked(IEnumerable<SkillAsk> asks) =>
        asks.GroupBy(a => a.Skill).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key).ToList();

    /// <summary>
    /// The skills a line names. Where several skills match the same words ("C#" and "C# / .NET", "SQL" inside "SQL
    /// Server"), only the one covering the most text is kept, and of equals the shortest name.
    /// </summary>
    /// <summary>The skills a piece of text names (round 3, CV4: the skills in a CV), the same way an advert's lines are read.</summary>
    public static IReadOnlyList<string> Named(string text) => SkillsIn(text).Distinct().ToList();

    private static IEnumerable<string> SkillsIn(string line)
    {
        var hits = Vocabulary
            .Select(s => (s.Name, Spans: s.Pattern.Matches(line).Select(m => (m.Index, End: m.Index + m.Length)).ToList()))
            .Where(h => h.Spans.Count > 0)
            .ToList();
        return hits.Where(h => !hits.Any(o => o.Name != h.Name && Covers(o.Spans, h.Spans) &&
                (!Covers(h.Spans, o.Spans) || o.Name.Length < h.Name.Length ||
                 (o.Name.Length == h.Name.Length && string.CompareOrdinal(o.Name, h.Name) < 0))))
            .Select(h => h.Name);
    }

    private static bool Covers(List<(int Index, int End)> outer, List<(int Index, int End)> inner) =>
        inner.All(i => outer.Any(o => o.Index <= i.Index && i.End <= o.End));

    /// <summary>A short line that isn't a list item and reads like a title rather than a sentence.</summary>
    private static bool IsHeading(string line) =>
        !line.StartsWith('-') && line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= HeadingWords && !line.EndsWith('.');

    /// <summary>
    /// A short label opening a longer line ("Nice to have: Rust", "Why join? A friendly team"), with its ":" or "?", or
    /// null. It sets the section like a heading.
    /// </summary>
    private static string? Label(string line)
    {
        var end = line.IndexOfAny([':', '?']);
        return end > 0 && !line.StartsWith('-') && line[..end].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 4
            ? line[..(end + 1)]
            : null;
    }

    /// <summary>What a heading starts, or null when it doesn't change the section (a short list item without a bullet).</summary>
    private static Section? HeadingSection(string heading) =>
        NiceCue().IsMatch(heading) ? Section.NiceToHave
        : EssentialHeading().IsMatch(heading) ? Section.Essential
        : heading.EndsWith(':') || heading.EndsWith('?') || OtherSection().IsMatch(heading) ? Section.None
        : null;

    /// <summary>Wording on the line itself, which beats the section: "would be a bonus", "must have".</summary>
    private static SkillNeed? LineNeed(string line) =>
        NiceCue().IsMatch(line) ? SkillNeed.NiceToHave
        : EssentialCue().IsMatch(line) ? SkillNeed.Essential
        : null;

    private static Regex Pattern(string pattern) =>
        new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    [GeneratedRegex(@"non-?essential|not essential|\bdesirable\b|\bdesired\b|nice[ -]to[ -]have|\ba (real |big |huge |definite )?bonus\b|bonus points|\ban? (added |real |big |distinct )?advantage\b|\badvantageous\b|\bbeneficial\b|\ba plus\b|\bideally\b|\bpreferred\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NiceCue();

    [GeneratedRegex(@"\bessential\b|\bmust\b|\bmandatory\b|\brequired\b|\brequirements?\b|\byou('ll| will) need\b|looking for|ideal candidate|about you|who you are|what you('ll| will)? ?(bring|have|need)|\bskills?\b|\bskill ?set\b|\bexperience\b|\bqualifications\b|person specification|\bprofile\b|\bcriteria\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EssentialHeading();

    [GeneratedRegex(@"\bessential\b|\bmust\b|\bmandatory\b|\brequired\b|\byou('ll| will) need\b|\ba must\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EssentialCue();

    [GeneratedRegex(@"\babout\b|\boffer\b|\bbenefits?\b|\bpackage\b|\bresponsibilit|\bduties\b|what you('ll| will) (do|be doing|get)|in return|\boverview\b|how to apply|\bdetails\b|who we are|\bperks\b|\bsalary\b|equal opportunit|why join|the role\b|the company\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OtherSection();

    [GeneratedRegex(@"\b(isn'?t|is not|aren'?t|are not|not|no|don'?t|do not|doesn'?t|does not)\b[^.]{0,60}?\b(required|needed|need|essential|necessary)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Negated();
}
