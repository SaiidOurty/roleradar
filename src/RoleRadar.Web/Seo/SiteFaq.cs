namespace RoleRadar.Web;

/// <summary>A question people ask about Role Radar, with its plain-text answer.</summary>
public sealed record FaqEntry(string Question, string Answer);

/// <summary>
/// The questions shown on /about and given to search engines as FAQPage structured data (#138): one list, so what the
/// page says and what the markup claims can't differ. Answers must stay true to How it works.
/// </summary>
public static class SiteFaq
{
    public static readonly IReadOnlyList<FaqEntry> All =
    [
        new("What is a ghost job?",
            "An advert for a role that isn't really open, or isn't being filled soon. Role Radar lowers the signal score of roles " +
            "the same advertiser re-posts as new and of roles still advertised more than 45 days after they first went up, and " +
            "shows each reason on the role's page."),
        new("Why does the same job appear several times on job boards?",
            "Several agencies often advertise one vacancy with rewritten titles, and advertisers re-post old adverts so they look " +
            "new. Role Radar merges adverts that describe the same job into one role and lists every advert under it."),
        new("How does Role Radar estimate a salary the advert hides?",
            "It takes the middle 50% of pay for similar roles at the same seniority that do state a salary, counting each role " +
            "once. It needs at least ten comparable roles, and estimates are always labelled as estimates."),
        new("Where do the adverts come from, and how often are they updated?",
            "From the Reed job API, searched every few hours across UK tech. Each advert is credited and links to the original " +
            "on reed.co.uk, where you apply."),
        new("Does a visa sponsor badge mean the employer will sponsor me?",
            "No. It means the employer advertises the role itself and holds an A-rated Skilled Worker licence on the Home Office " +
            "register, so it can sponsor. Whether it will for this role is up to the employer."),
        new("Is Role Radar free, and does it keep my data?",
            "It's free and has no accounts. Your applications and saved searches stay in your own browser. There's no advertising, " +
            "and visits are counted with Google Analytics only if you accept its cookies."),
    ];
}
