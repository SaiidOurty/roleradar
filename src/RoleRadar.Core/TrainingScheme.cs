using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// Paid-training schemes (#167): adverts like "Data Analyst Trainee" from training providers, which usually sell a course
/// ("get your course fees back", "spread the cost of your training over 12 months") rather than offer a job. A role is
/// one when an advert (its snippet or full text) talks about course fees, when a known training provider advertises it, or when a
/// trainee title is copied into many places (<see cref="PlaceSpread"/>). A trainee title alone isn't enough: real
/// employers hire trainees too.
/// </summary>
public static partial class TrainingScheme
{
    /// <summary>The signal code an advert's full text gets when it talks about paying for the course.</summary>
    public const string CourseCode = "training.course-fees";

    /// <summary>The flag a training scheme's signal carries.</summary>
    public const string FlagCode = "training-scheme";

    public const string Label = "Training scheme (likely a paid course)";

    /// <summary>
    /// Advertisers whose trainee adverts sell courses, seen on Reed in December 2026, as <see cref="Text.PosterKey"/> keys.
    /// </summary>
    private static readonly HashSet<string> Providers = new[]
    {
        "ITOL Recruit", "IT Career Switch", "Netcom Online Learning", "Qualify Nation Recruitment", "IT Qualify Ltd T/A IT Certify",
    }.Select(Text.PosterKey).ToHashSet(StringComparer.Ordinal);

    /// <summary>The code for an advert's full text: <see cref="CourseCode"/> when it talks about paying for the course.</summary>
    public static IEnumerable<string> Codes(string fullText)
    {
        if (CourseFees().IsMatch(fullText)) yield return CourseCode;
    }

    /// <summary>Why this role looks like a paid-training scheme, in plain words; null when it doesn't.</summary>
    public static string? Reason(RoleCluster role, PlaceSpread? spread)
    {
        if (role.Listings.Any(l => AdvertText.Codes(l.TextSignals).Contains(CourseCode) || CourseFees().IsMatch(l.Description)))
            return "The advert talks about course fees or paying for training.";
        if (role.Listings.FirstOrDefault(l => Providers.Contains(Text.PosterKey(l.Company))) is { } provider)
            return $"{provider.Company} is a training provider.";
        if (spread is not null && TraineeTitle().IsMatch(role.Title))
            return $"A trainee advert copied into {spread.Places} places.";
        return null;
    }

    /// <summary>The flag a scheme gets: a label with its reason, taking no points (the course may be what someone wants).</summary>
    public static SignalFlag? Flag(RoleCluster role, PlaceSpread? spread) => Reason(role, spread) is { } why
        ? new SignalFlag(FlagCode, FlagSeverity.Warning,
            $"{Label}. {why} Schemes like this usually sell a course, often with a \"job guarantee\" or a refund of the fees, " +
            "rather than offer a job. Check what you would pay, and what the guarantee really promises, before you apply.", 0)
        : null;

    [GeneratedRegex(@"\bcourse fees?\b|\b(cost|price) of (your|the) (training|course)\b|\bjob guarantee\b|\bfees? back\b|\b(training|study|career change) programme fees?\b|\bflexible payment (options|plans?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CourseFees();

    [GeneratedRegex(@"\b(trainee|traineeship|practicum|career switch|no experience (needed|required))\b", RegexOptions.IgnoreCase)]
    private static partial Regex TraineeTitle();
}
