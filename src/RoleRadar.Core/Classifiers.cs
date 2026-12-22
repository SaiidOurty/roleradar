using System.Text.RegularExpressions;

namespace RoleRadar.Core;

public static class SeniorityClassifier
{
    public static Seniority FromTitle(string? title)
    {
        var tokens = Text.TitleTokens(title);
        if (tokens.Overlaps(["lead", "principal", "staff", "head", "architect", "manager"])) return Seniority.Lead;
        if (tokens.Contains("senior")) return Seniority.Senior;
        if (tokens.Overlaps(["junior", "trainee", "apprentice"])) return Seniority.Junior;
        if (tokens.Contains("mid")) return Seniority.Mid;
        return Seniority.Unknown;
    }
}

/// <summary>
/// Guesses whether an advertiser is a recruitment agency when the job board does not say.
/// Deliberately conservative: "consulting" alone is not treated as an agency.
/// </summary>
public static class AgencyDetector
{
    private static readonly string[] AgencyWords =
    [
        "recruitment", "recruiting", "recruiters", "resourcing", "staffing", "talent",
        "personnel", "headhunt", "headhunters", "search and selection", "appointments",
    ];

    public static PosterType Classify(string? company, PosterType reportedBySource = PosterType.Unknown)
    {
        if (reportedBySource != PosterType.Unknown) return reportedBySource;
        var c = Text.Canonicalise(company);
        if (c.Length == 0) return PosterType.Unknown;
        return AgencyWords.Any(w => c.Contains(w, StringComparison.Ordinal))
            ? PosterType.Agency
            : PosterType.Unknown;
    }
}

/// <summary>Rule-based checks for common UK job-scam patterns (Report Fraud, Which? and JobsAware guidance).</summary>
public static partial class ScamDetector
{
    /// <summary>Every scam sign's code starts with this.</summary>
    public const string CodePrefix = "scam.";
    public const string FeeCode = "scam.upfront-fee";

    private static readonly (Regex Pattern, FlagSeverity Severity, string Code, string Message)[] Rules =
    [
        (MessagingApp(), FlagSeverity.High, "scam.messaging-app",
            "Asks you to move to WhatsApp, Telegram or Signal. Genuine UK employers rarely recruit this way."),
        (UpfrontFee(), FlagSeverity.High, FeeCode,
            "Mentions an upfront, training, registration or equipment fee. Legitimate jobs don't charge you to start, " +
            "and UK employment agencies are banned by law from charging you for finding you work."),
        (BankOrIdUpFront(), FlagSeverity.Warning, "scam.personal-details",
            "Asks for bank details, your National Insurance number or a copy of your passport before any interview. " +
            "Employers need these only once they've offered you the job."),
        (NoInterview(), FlagSeverity.Warning, "scam.no-interview",
            "Offers the job without an interview. Real employers meet the people they hire."),
        (CryptoPayment(), FlagSeverity.High, "scam.crypto",
            "Mentions payment in cryptocurrency or gift cards."),
        (PersonalEmail(), FlagSeverity.Warning, "scam.personal-email",
            "Contact address is a free personal email (Gmail, Outlook, Yahoo) rather than a company domain."),
        (TooGood(), FlagSeverity.Warning, "scam.too-good",
            "Promises high pay with no experience or for very little work."),
        (Urgency(), FlagSeverity.Info, "scam.pressure",
            "Uses pressure language (\"act now\", \"limited spaces\")."),
    ];

    /// <summary>What each sign looks for, in plain words, for the page that explains the check (#136).</summary>
    public static IReadOnlyList<string> Signs { get; } = [.. Rules.Select(r => r.Message)];

    /// <summary>Points a scam sign takes off the score: enough for one high-risk sign to sink a role on its own.</summary>
    public static int Penalty(FlagSeverity severity) => severity switch { FlagSeverity.High => 40, FlagSeverity.Warning => 15, _ => 5 };

    /// <summary>
    /// The scam signs in one advert: its title and snippet, plus any found in the full text when its details were read.
    /// </summary>
    public static IEnumerable<SignalFlag> ForListing(JobListing listing)
    {
        var inFullText = AdvertText.Codes(listing.TextSignals).ToHashSet();
        return Check($"{listing.Title}\n{listing.Description}")
            .Concat(Rules.Where(r => inFullText.Contains(r.Code)).Select(Flag));
    }

    private static SignalFlag Flag((Regex Pattern, FlagSeverity Severity, string Code, string Message) r) =>
        new(r.Code, r.Severity, r.Message, -Penalty(r.Severity));

    public static IReadOnlyList<SignalFlag> Check(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var lower = text.ToLowerInvariant();
        return Rules
            .Where(r => r.Pattern.IsMatch(lower))
            .Select(Flag)
            .ToList();
    }

    [GeneratedRegex(@"\b(whatsapp|telegram|signal app|text me on)\b")]
    private static partial Regex MessagingApp();

    [GeneratedRegex(@"\b(upfront|training|registration|starter|admin|equipment|dbs)\s+(fee|fees|cost|payment)\b|\bpay\s+(for|a)\s+(your\s+)?(own\s+)?(training|kit|equipment|laptop)\b")]
    private static partial Regex UpfrontFee();

    [GeneratedRegex(@"\b(send|provide|share|email|forward)\s+(us\s+|me\s+)?(your\s+)?(bank (details|account)|sort code|national insurance number|ni number|(a\s+)?(copy|scan|photo) of your passport)\b")]
    private static partial Regex BankOrIdUpFront();

    [GeneratedRegex(@"\b(no interview (needed|required|necessary)|without (an |any )?interview|hired (immediately|instantly|on the spot)|instant (job )?offer)\b")]
    private static partial Regex NoInterview();

    /// <summary>Stated pay at least this many times the typical pay for similar roles looks too good to be true.</summary>
    public const decimal UnrealisticPayMultiple = 2m;

    /// <summary>How many similar salaried adverts the comparison needs before it says anything.</summary>
    public const int UnrealisticPayMinimumSample = 10;

    /// <summary>
    /// JobsAware's "unrealistic salary" sign: the lowest stated annual pay is at least double the median of similar roles.
    /// Day rates are left out, and so are small samples, where one odd advert would move the median.
    /// </summary>
    public static SignalFlag? UnrealisticPay(RoleCluster role, SalaryEstimate? typical)
    {
        if (typical is not { SampleSize: >= UnrealisticPayMinimumSample } t) return null;
        var lowest = role.Listings
            .Select(l => l.AnnualSalaryRange?.Min)
            .Min();
        if (lowest is not { } pay || pay < UnrealisticPayMultiple * t.Median) return null;
        return new("scam.unrealistic-pay", FlagSeverity.Warning,
            $"Pays from £{pay:N0}, at least double the £{t.Median:N0} median of {t.SampleSize} similar adverts. " +
            "Unrealistic pay is a common sign of a fake job.", -Penalty(FlagSeverity.Warning));
    }

    [GeneratedRegex(@"\b(paid|payment|salary)\b.{0,30}\b(crypto|cryptocurrency|bitcoin|usdt|gift ?cards?)\b")]
    private static partial Regex CryptoPayment();

    [GeneratedRegex(@"[a-z0-9._%+-]+@(gmail|googlemail|outlook|hotmail|yahoo|icloud|proton)\.")]
    private static partial Regex PersonalEmail();

    [GeneratedRegex(@"\bno experience (needed|required|necessary)\b.{0,80}£\s?\d{3,}\s?(per|a|/)\s?(day|week)|earn £\s?\d{3,}\s?(per|a|/)\s?(day|week)\s+from home")]
    private static partial Regex TooGood();

    [GeneratedRegex(@"\b(act now|limited (spaces|places|spots)|apply immediately or|only \d+ (spaces|places) left)\b")]
    private static partial Regex Urgency();
}
