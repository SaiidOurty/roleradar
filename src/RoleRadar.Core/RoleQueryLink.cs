using System.Globalization;

namespace RoleRadar.Core;

/// <summary>
/// A role search's URL parameters (<c>q=react&amp;mode=remote&amp;near=CB2…</c>) read back into the <see cref="RoleQuery"/>
/// that <see cref="RoleQuery.ToParameters"/> wrote. One reader for the roles page, <c>/api/roles</c>, <c>/feed.xml</c> and
/// saved searches. A bad value is left out and named: the API refuses the request with its message; the page ignores it
/// and says so.
/// </summary>
public static class RoleQueryLink
{
    /// <summary>Every parameter a search can have, in the order they're written and checked.</summary>
    public static readonly IReadOnlyList<string> Names =
        ["category", "q", "minScore", "sponsor", "mode", "contract", "ir35", "verdict", "skills", UnknownSkills, "training", HideClearance, HideUkNationalsOnly,
         "near", "radius", "remote", "unlocated"];

    /// <summary>With <c>skills</c>, keeps roles whose essential skills aren't known: <c>unknownSkills=true</c> (round 4, PR 04).</summary>
    public const string UnknownSkills = "unknownSkills";

    /// <summary>Leaves out roles needing security clearance: <c>hideClearance=1</c> (round 3, PR 07).</summary>
    public const string HideClearance = "hideClearance";

    /// <summary>Leaves out roles open to sole UK nationals only: <c>hideUkNationalsOnly=1</c>.</summary>
    public const string HideUkNationalsOnly = "hideUkNationalsOnly";

    /// <summary>The old name for <see cref="HideClearance"/>, the other way round (<c>clearance=false</c>): links saved with it still open.</summary>
    public const string OldClearance = "clearance";

    /// <param name="Query">The search, without its place: <see cref="Near"/> is only a label until it's looked up.</param>
    /// <param name="Near">The place as the link gives it; null when there's none (or it was refused).</param>
    /// <param name="Problems">Values left out, in parameter order.</param>
    public sealed record Reading(RoleQuery Query, string? Near, IReadOnlyList<Problem> Problems);

    /// <summary>A value left out of a search, and why, in words the API sends back.</summary>
    public sealed record Problem(string Parameter, string Message);

    /// <summary>
    /// <see cref="Read"/> from a query string as a browser writes it ("?q=senior+react&amp;mode=remote"): names in any case,
    /// "+" or "%20" for spaces, the first value when a name repeats.
    /// </summary>
    public static Reading ReadQueryString(string? query)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in (query ?? "").TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            var name = Unescape(parts[0]);
            if (name.Length > 0) values.TryAdd(name, parts.Length > 1 ? Unescape(parts[1]) : "");
        }
        return Read(name => values.GetValueOrDefault(name));

        static string Unescape(string text) => Uri.UnescapeDataString(text.Replace('+', ' '));
    }

    /// <param name="value">A parameter's value by name (unescaped), or null when the link doesn't have it.</param>
    public static Reading Read(Func<string, string?> value)
    {
        var problems = new List<Problem>();
        string? Text(string name) => value(name) is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        void Refuse(string name, string message) => problems.Add(new Problem(name, message));

        string? category = null;
        if (Text("category") is { } key && !string.Equals(key, Categories.AllKey, StringComparison.OrdinalIgnoreCase))
        {
            category = Categories.Find(key)?.Key;
            if (category is null) Refuse("category", "Unknown category.");
        }

        int? minScore = null;
        if (Text("minScore") is { } score)
        {
            if (int.TryParse(score, NumberStyles.Integer, CultureInfo.InvariantCulture, out var s)) minScore = s;
            else Refuse("minScore", "minScore must be a whole number.");
        }

        var sponsor = Flag("sponsor");

        WorkMode? mode = null;
        if (Text("mode") is { } m)
        {
            if (TryNamedEnum<WorkMode>(m, out var parsed) && parsed != WorkMode.Unknown) mode = parsed;
            else Refuse("mode", "mode must be remote, hybrid or office.");
        }

        var contract = Flag("contract");

        Ir35? ir35 = null;
        if (Text("ir35") is { } i)
        {
            ir35 = i.ToLowerInvariant() switch { "outside" => Ir35.Outside, "inside" => Ir35.Inside, _ => null };
            if (ir35 is null) Refuse("ir35", "ir35 must be outside or inside.");
        }

        Verdict? verdict = null;
        if (Text("verdict") is { } v)
        {
            if (TryNamedEnum<Verdict>(v, out var parsed)) verdict = parsed;
            else Refuse("verdict", "verdict must be likelyreal, mixedsignals or treatwithcaution.");
        }

        var skills = SkillSet.Parse(Text("skills"), out var unknownSkills);
        if (unknownSkills.Count > 0)
            Refuse("skills", $"Unknown skill: {string.Join(", ", unknownSkills)}. Skill names are as /api/roles lists them, separated by {SkillSet.Separator}.");
        var includeUnknownSkills = Flag(UnknownSkills);
        if (includeUnknownSkills is not null && skills is not { Count: > 0 }) Refuse(UnknownSkills, $"{UnknownSkills} needs skills (the skills you have).");
        var training = Flag("training");
        var hideClearance = Hide(HideClearance) ?? (Flag(OldClearance) is { } include ? !include : null);
        var hideNationalsOnly = Hide(HideUkNationalsOnly);

        // Only a district goes into links and lookups: a full postcode is refused before anything is looked up.
        var near = Text("near");
        if (near is not null && VisitorPlaceInput.Parse(near).Input is { WasFullPostcode: true } typed)
        {
            Refuse("near", $"near takes a town, city or postcode district: send {typed.District}, not a full postcode.");
            near = null;
        }

        int? radius = null;
        bool? remote = null, unlocated = null;
        if (Text("near") is not null)
        {
            if (Text("radius") is { } r)
            {
                if (int.TryParse(r, NumberStyles.Integer, CultureInfo.InvariantCulture, out var miles) && RoleQuery.RadiusOptions.Contains(miles)) radius = miles;
                else Refuse("radius", $"radius must be {string.Join(", ", RoleQuery.RadiusOptions)} (miles).");
            }
            remote = Flag("remote");
            unlocated = Flag("unlocated");
        }
        else
        {
            foreach (var name in new[] { "radius", "remote", "unlocated" }.Where(n => Text(n) is not null))
                Refuse(name, "radius, remote and unlocated need near (a town, city or postcode district).");
        }

        var query = new RoleQuery(minScore, Text("q"), category, sponsor == true, mode, contract, ir35, verdict,
            Radius: radius, IncludeRemote: remote ?? true, IncludeUnlocated: unlocated == true, Skills: skills, IncludeTrainingSchemes: training ?? true,
            IncludeClearance: hideClearance != true, IncludeUkNationalsOnly: hideNationalsOnly != true,
            IncludeUnknownSkills: includeUnknownSkills == true && skills is { Count: > 0 });
        return new Reading(query, near, problems);

        // A "hide" box: 1 or true hides, 0 or false doesn't.
        bool? Hide(string name)
        {
            if (Text(name) is not { } f) return null;
            if (f == "1" || f.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (f == "0" || f.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
            Refuse(name, $"{name} must be 1 (hide) or 0.");
            return null;
        }

        bool? Flag(string name)
        {
            if (Text(name) is not { } f) return null;
            if (bool.TryParse(f, out var b)) return b;
            Refuse(name, $"{name} must be true or false.");
            return null;
        }
    }

    // Enum.TryParse also accepts numbers ("2"), which would make "mode=2" a valid filter: names only.
    private static bool TryNamedEnum<T>(string value, out T parsed) where T : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out parsed) && !int.TryParse(value, out _);
}
