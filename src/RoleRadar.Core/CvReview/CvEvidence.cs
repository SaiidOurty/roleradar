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

    /// <summary>Words that start a bullet about something done. Past-tense words ending "-ed" count too, apart from <see cref="Weak"/>.</summary>
    private static readonly HashSet<string> Actions = new(StringComparer.OrdinalIgnoreCase)
    {
        "led", "built", "ran", "won", "made", "grew", "cut", "wrote", "drove", "set", "took", "brought", "taught", "sold", "spoke", "shipped",
        "began", "rebuilt", "rewrote", "overhauled", "owned", "own", "lead", "build", "design", "deliver", "develop", "create", "launch",
    };

    /// <summary>Past-tense starts that say you were present, not what you did.</summary>
    private static readonly HashSet<string> Weak = new(StringComparer.OrdinalIgnoreCase)
    {
        "worked", "assisted", "helped", "participated", "involved", "tasked", "required", "supported", "used", "attended", "exposed", "gained",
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
        var numbers = bullets.Count(b => Number().IsMatch(b));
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
    private static string NothingRead(CvReading cv, IReadOnlyList<(DateOnly Start, IReadOnlyList<string> Bullets)> jobs) =>
        cv.Section(CvSectionKind.Experience) is not { } experience
            ? "We couldn't find an Experience section, so your jobs can't be checked. Use a plain heading such as \"Experience\" or \"Work experience\"."
            : jobs.Count == 0
                ? $"We couldn't read your jobs under \"{experience.Heading}\". Put each job's dates on its title line (\"Jan 2020 – Present\") and each achievement on its own bullet."
                : "No bullet points were read under Experience, so this can't be checked. Put each achievement on its own bullet.";

    /// <summary>Whether a line starts with a bullet mark (•, -, *, – and the like).</summary>
    public static bool HasBulletMark(string line) => Mark().IsMatch(line);

    private const string RecentWhy = "Recruiters skimmed a CV for about 7.4 seconds at first (Ladders), and they start at the top: your latest job is where detail is read.";

    private const string LaddersWhy = "In the Ladders eye-tracking study, bold titles and bulleted accomplishments did well and long sentences did worse. A bullet that starts with what you did, with a number, is that kind of accomplishment.";

    private static CvCheck Recent(IReadOnlyList<(DateOnly Start, IReadOnlyList<string> Bullets)> jobs)
    {
        var dated = jobs.Where(j => j.Start != DateOnly.MinValue).ToList();
        if (dated.Count < 2)
            return new("recent", CvPart.Evidence, CvCheckStatus.Note, "Most detail on your latest job",
                "Fewer than two dated jobs were found, so this can't be compared.", RecentWhy, CvSource.Ladders);
        var latest = dated.MaxBy(j => j.Start);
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
    public static IReadOnlyList<(DateOnly Start, IReadOnlyList<string> Bullets)> Jobs(CvReading cv, DateOnly today)
    {
        var lines = cv.Section(CvSectionKind.Experience)?.Lines ?? [];
        var marked = lines.Any(HasBulletMark);
        var jobs = new List<(DateOnly Start, List<string> Bullets)>();
        foreach (var line in lines)
        {
            if (CvDates.In([line], today) is { Count: > 0 } dates) { jobs.Add((dates[0].Start, [])); continue; }
            var isBullet = marked ? Mark().IsMatch(line) : line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 5;
            if (!isBullet) continue;
            if (jobs.Count == 0) jobs.Add((DateOnly.MinValue, []));
            jobs[^1].Bullets.Add(Mark().Replace(line, "").Trim());
        }
        return jobs.Select(j => (j.Start, (IReadOnlyList<string>)j.Bullets)).ToList();
    }

    public static bool StartsWithAction(string bullet)
    {
        var first = FirstWord().Match(bullet).Value;
        if (first.Length == 0 || Weak.Contains(first)) return false;
        return Actions.Contains(first) || (first.Length > 4 && first.EndsWith("ed", StringComparison.OrdinalIgnoreCase));
    }

    private static string UiCount(int bullets) => bullets == 1 ? "1 bullet" : $"{bullets} bullets";

    private static double Share(int count, int of) => of == 0 ? 0 : (double)count / of;

    private static string Cut(string text) => text.Length <= 60 ? text : text[..57] + "…";

    [GeneratedRegex(@"^\s*[•\-\*–·▪●◦]\s*")]
    private static partial Regex Mark();

    [GeneratedRegex(@"^[A-Za-z]+")]
    private static partial Regex FirstWord();

    [GeneratedRegex(@"\d|%|£|\$|€")]
    private static partial Regex Number();

    [GeneratedRegex(@"\bresponsible for\b|\bduties (included|include)\b|\btasked with\b|\binvolved in\b|\bin charge of\b|\bmy role (was|involved)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Duty();
}
