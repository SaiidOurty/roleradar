using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// The evidence checks on a CV's experience (round 3, CV3): bullets that start with what you did, carry a number, and
/// say what changed rather than listing duties; and the most detail on the most recent job. Rule-based, never AI.
/// </summary>
public static partial class CvEvidence
{
    /// <summary>Shares of bullets that pass: at least this many start with an action, and at least this many have a number.</summary>
    public const double VerbShare = 0.6, NumberShare = 0.4;

    /// <summary>
    /// Verbs that start a bullet about something done (round 4, PR 10), in the present ("Manage"): their past ("Managed"),
    /// "-s" ("Manages") and "-ing" ("Managing") forms count too. A list, not a rule about "-ed", so "Indeed" and "Need"
    /// aren't actions and "Dealt" is. British and American spellings both.
    /// </summary>
    private static readonly string[] ActionVerbs =
    [
        "accelerate", "achieve", "add", "administer", "advise", "analyse", "analyze", "architect", "audit", "automate", "begin",
        "bring", "build", "coach", "collaborate", "configure", "consolidate", "coordinate", "create", "cut", "deal", "debug",
        "decrease", "define", "deliver", "deploy", "design", "develop", "diagnose", "digitise", "digitize", "direct", "document",
        "double", "drive", "eliminate", "enable", "engineer", "establish", "evaluate", "expand", "facilitate", "fix", "generate",
        "grow", "guide", "halve", "handle", "hire", "identify", "implement", "improve", "increase", "initiate", "install",
        "integrate", "introduce", "investigate", "launch", "lead", "maintain", "make", "manage", "map", "mentor", "merge",
        "migrate", "model", "modernise", "modernize", "monitor", "negotiate", "onboard", "optimise", "optimize", "organise",
        "organize", "overhaul", "oversee", "own", "pilot", "plan", "present", "prioritise", "prioritize", "produce", "propose",
        "prototype", "publish", "raise", "rebuild", "recover", "recruit", "redesign", "reduce", "refactor", "release", "remove",
        "replace", "research", "resolve", "restructure", "review", "rewrite", "run", "save", "scale", "secure", "sell", "set",
        "ship", "simplify", "solve", "speak", "speed", "standardise", "standardize", "start", "streamline", "teach", "test",
        "train", "transform", "triage", "troubleshoot", "upgrade", "win", "write",
    ];

    /// <summary>Past and "-ing" forms the regular rules don't make.</summary>
    private static readonly string[] IrregularForms =
    [
        "began", "beginning", "brought", "built", "rebuilt", "cut", "cutting", "dealt", "drove", "grew", "led", "made", "mapped",
        "mapping", "oversaw", "planned", "planning", "ran", "running", "set", "setting", "shipped", "shipping", "sold", "spoke",
        "sped", "taught", "won", "winning", "wrote", "rewrote",
    ];

    private static readonly HashSet<string> Actions = new(
        ActionVerbs.SelectMany(Forms).Concat(IrregularForms), StringComparer.OrdinalIgnoreCase);

    /// <summary>Starts that say you were present, not what you did; never an action, in any form.</summary>
    private static readonly HashSet<string> Weak = new(StringComparer.OrdinalIgnoreCase)
    {
        "worked", "assisted", "helped", "participated", "involved", "tasked", "required", "supported", "used", "attended", "exposed", "gained",
        "work", "assist", "help", "participate", "support", "use", "attend", "working", "assisting", "helping", "supporting", "using",
    };

    /// <summary>
    /// Products whose version number isn't a result ("Windows 11", "iOS 17"), besides the skills Role Radar reads in adverts
    /// ("C# 12", ".NET 8", "Python 3.11"), which <see cref="SkillNeeds.Named"/> recognises.
    /// </summary>
    private static readonly HashSet<string> Products = new(StringComparer.OrdinalIgnoreCase)
    {
        "windows", "ios", "android", "macos", "ubuntu", "debian", "office", "excel", "html", "css", "es", "ecmascript", "oracle",
        "server", "studio", "unity", "unreal", "iphone", "version", "v", "release", "sprint", "phase", "level", "tier", "gen", "web",
    };

    public static IReadOnlyList<CvCheck> Check(CvReading cv, DateOnly today)
    {
        var jobs = Jobs(cv, today);
        var bullets = jobs.SelectMany(j => j.Bullets).ToList();
        if (bullets.Count == 0)
        {
            var none = NothingRead(cv, jobs);
            return
            [
                new("verbs", CvPart.Evidence, CvCheckStatus.Note, "Bullets start with what you did", none, LaddersWhy, CvSource.Ladders),
                new("numbers", CvPart.Evidence, CvCheckStatus.Note, "Numbers show the result", none, LaddersWhy, CvSource.Ladders),
                new("duties", CvPart.Evidence, CvCheckStatus.Note, "Results, not duties", none, LaddersWhy, CvSource.Ladders),
                new("recent", CvPart.Evidence, CvCheckStatus.Note, "Most detail on your latest job", none, RecentWhy, CvSource.Ladders),
            ];
        }
        var verbs = bullets.Count(StartsWithAction);
        var numbers = bullets.Count(HasNumber);
        var duties = bullets.Where(b => Duty().IsMatch(b)).ToList();
        return
        [
            new("verbs", CvPart.Evidence, Share(verbs, bullets.Count) >= VerbShare ? CvCheckStatus.Pass : CvCheckStatus.Fix, "Bullets start with what you did",
                $"{verbs} of {UiCount(bullets.Count)} start with an action (\"Led\", \"Built\", \"Cut\").", LaddersWhy, CvSource.Ladders),
            new("numbers", CvPart.Evidence, Share(numbers, bullets.Count) >= NumberShare ? CvCheckStatus.Pass : CvCheckStatus.Fix, "Numbers show the result",
                $"{numbers} of {UiCount(bullets.Count)} have a number (%, £, time, users, volume).", LaddersWhy, CvSource.Ladders),
            new("duties", CvPart.Evidence, duties.Count == 0 ? CvCheckStatus.Pass : CvCheckStatus.Fix, "Results, not duties",
                duties.Count == 0 ? "No bullets read as a list of duties." : $"{duties.Count} {(duties.Count == 1 ? "bullet reads" : "bullets read")} as a duty, such as \"{Cut(duties[0])}\". Say what changed because of you.",
                LaddersWhy, CvSource.Ladders),
            Recent(jobs),
        ];
    }

    /// <summary>
    /// Why the evidence checks couldn't run, said plainly (round 4, PR 02): no Experience heading was found; one was found
    /// but no jobs could be read under it; or jobs were read without bullets.
    /// </summary>
    private static string NothingRead(CvReading cv, IReadOnlyList<CvJob> jobs) =>
        cv.Section(CvSectionKind.Experience) is not { } experience
            ? "We couldn't find an Experience section, so your jobs can't be checked. Use a plain heading such as \"Experience\" or \"Work experience\"."
            : jobs.Count == 0
                ? $"We couldn't read your jobs under \"{experience.Heading}\". Put each job's dates on its title line (\"Jan 2020 – Present\") and each achievement on its own bullet."
                : "No bullet points were read under Experience, so this can't be checked. Put each achievement on its own bullet.";

    /// <summary>Whether a line starts with a bullet mark (•, -, *, – and the like).</summary>
    public static bool HasBulletMark(string line) => Mark().IsMatch(line);

    private const string RecentWhy = "Recruiters skimmed a CV for about 7.4 seconds at first (Ladders), and they start at the top: your latest job is where detail is read.";

    private const string LaddersWhy = "In the Ladders eye-tracking study, bold titles and bulleted accomplishments did well and long sentences did worse. A bullet that starts with what you did, with a number, is that kind of accomplishment.";

    private static CvCheck Recent(IReadOnlyList<CvJob> jobs)
    {
        var dated = jobs.Where(j => j.Period is not null).ToList();
        if (dated.Count < 2)
            return new("recent", CvPart.Evidence, CvCheckStatus.Note, "Most detail on your latest job",
                "Fewer than two dated jobs were found, so this can't be compared.", RecentWhy, CvSource.Ladders);
        var latest = CvJob.Latest(dated)!;
        var most = dated.Max(j => j.Bullets.Count);
        return new("recent", CvPart.Evidence, latest.Bullets.Count >= most ? CvCheckStatus.Pass : CvCheckStatus.Fix, "Most detail on your latest job",
            latest.Bullets.Count >= most ? $"Your latest job has the most bullets ({latest.Bullets.Count})."
                : $"Your latest job has {latest.Bullets.Count} {(latest.Bullets.Count == 1 ? "bullet" : "bullets")}; an older one has {most}.",
            RecentWhy, CvSource.Ladders);
    }

    /// <summary>
    /// The jobs under Experience: each starts at a line with a period on it, and its bullets are the lines after it. When
    /// no line starts with a bullet mark, any line of five words or more counts as one.
    /// </summary>
    public static IReadOnlyList<CvJob> Jobs(CvReading cv, DateOnly today)
    {
        var lines = cv.Section(CvSectionKind.Experience)?.Lines ?? [];
        var marked = lines.Any(HasBulletMark);
        var jobs = new List<(CvDateRange? Period, List<string> Bullets)>();
        foreach (var line in lines)
        {
            if (CvDates.In([line], today) is { Count: > 0 } dates) { jobs.Add((dates[0], [])); continue; }
            var isBullet = marked ? Mark().IsMatch(line) : line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 5;
            if (!isBullet) continue;
            if (jobs.Count == 0) jobs.Add((null, []));
            jobs[^1].Bullets.Add(Mark().Replace(line, "").Trim());
        }
        return jobs.Select(j => new CvJob(j.Period, j.Bullets)).ToList();
    }

    public static bool StartsWithAction(string bullet)
    {
        var first = FirstWord().Match(bullet).Value;
        return first.Length > 0 && !Weak.Contains(first) && Actions.Contains(first);
    }

    /// <summary>
    /// Whether a bullet has a number that shows a result (round 4, PR 10): a %, £, $ or €, or digits that aren't a year, a
    /// version ("C# 12", ".NET 8", "Python 3.11", "Windows 11") or part of a name ("S3", "EC2", "ES6", "OAuth2").
    /// </summary>
    public static bool HasNumber(string bullet)
    {
        if (Money().IsMatch(bullet)) return true;
        var text = YearInDate().Replace(bullet, " ");
        text = CodeName().Replace(text, " ");
        text = Version().Replace(text, m => IsProduct(m.Groups["name"].Value) ? " " : m.Value);
        return Digit().IsMatch(text);
    }

    private static bool IsProduct(string name)
    {
        var last = name.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1];
        // Only the word just before the number: "Taught Python to 30 students" keeps its 30.
        return Products.Contains(last.Trim('.')) || SkillNeeds.Named(last).Count > 0;
    }

    /// <summary>A verb and its "-s", past and "-ing" forms by the regular rules.</summary>
    private static IEnumerable<string> Forms(string verb)
    {
        yield return verb;
        yield return verb.EndsWith('s') || verb.EndsWith("sh", StringComparison.Ordinal) || verb.EndsWith('x') ? verb + "es" : verb.EndsWith('y') && !"aeiou".Contains(verb[^2]) ? verb[..^1] + "ies" : verb + "s";
        yield return verb.EndsWith('e') ? verb + "d" : verb.EndsWith('y') && !"aeiou".Contains(verb[^2]) ? verb[..^1] + "ied" : verb + "ed";
        yield return verb.EndsWith('e') && !verb.EndsWith("ee", StringComparison.Ordinal) ? verb[..^1] + "ing" : verb + "ing";
    }

    private static string UiCount(int bullets) => bullets == 1 ? "1 bullet" : $"{bullets} bullets";

    private static double Share(int count, int of) => of == 0 ? 0 : (double)count / of;

    private static string Cut(string text) => text.Length <= 60 ? text : text[..57] + "…";

    [GeneratedRegex(@"^\s*[•\-\*–·▪●◦]\s*")]
    private static partial Regex Mark();

    [GeneratedRegex(@"^[A-Za-z]+")]
    private static partial Regex FirstWord();

    [GeneratedRegex(@"%|£|\$|€")]
    private static partial Regex Money();

    [GeneratedRegex(@"\d")]
    private static partial Regex Digit();

    /// <summary>A year in a date: after "in", "since" and the like, beside a month, in brackets, or in a span of years.</summary>
    [GeneratedRegex(@"\b(?:in|since|from|by|during|until|till|throughout|before|after|of|early|late|mid|summer|spring|autumn|winter|q[1-4]|jan\w*|feb\w*|mar\w*|apr\w*|may|jun\w*|jul\w*|aug\w*|sep\w*|oct\w*|nov\w*|dec\w*)[\s-]+(?:19|20)\d{2}\b|\((?:19|20)\d{2}\)|\b(?:19|20)\d{2}\s*(?:-|–|—|to)\s*(?:(?:19|20)\d{2}|present|now)\b", RegexOptions.IgnoreCase)]
    private static partial Regex YearInDate();

    /// <summary>A name with digits in it, letters first: "S3", "EC2", "ES6", "OAuth2", "Web3".</summary>
    [GeneratedRegex(@"\b[A-Za-z]+\d[A-Za-z\d]*\b")]
    private static partial Regex CodeName();

    /// <summary>One or two words, then a version number not followed by a unit ("React 18", "SQL Server 2019", "v2").</summary>
    [GeneratedRegex(@"(?<name>(?:[A-Za-z.#+]+\s)?[A-Za-z.#+]+)\s*v?(?<number>\d+(?:\.\d+)*)(?![\d.,]|\s*(?:%|x\b|k\b|m\b|\+|hours?|days?|weeks?|months?|years?|people|users|engineers|developers|customers|clients|teams?|members|services|apps?|sites?|pages|tests|tickets))", RegexOptions.IgnoreCase)]
    private static partial Regex Version();

    [GeneratedRegex(@"\bresponsible for\b|\bduties (included|include)\b|\btasked with\b|\binvolved in\b|\bin charge of\b|\bmy role (was|involved)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Duty();
}
