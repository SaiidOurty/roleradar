namespace RoleRadar.Core;

/// <summary>
/// What UK full-time employees in one occupation actually earn, from the ONS Annual Survey of Hours and Earnings.
/// <paramref name="Percentiles"/> pairs a percentile (10 to 90, 50 being the median) with gross annual pay;
/// ONS withholds a percentile when too few people answered, so some are missing.
/// </summary>
public sealed record OnsOccupation(string Code, string Name, int JobsThousands, decimal Mean, IReadOnlyList<(int Percentile, decimal Pay)> Percentiles)
{
    public decimal Median => Percentiles.First(p => p.Percentile == 50).Pay;
}

/// <summary>Where a salary sits in an occupation's national pay spread.</summary>
public sealed record PayPosition(int Percentile, bool BelowRange, bool AboveRange);

/// <summary>Advertised pay for a group of live roles against the national figure for their occupation.</summary>
public sealed record OnsComparison(OnsOccupation Occupation, int Roles, decimal AdvertisedMedian, PayPosition Position)
{
    public decimal Gap => AdvertisedMedian - Occupation.Median;
}

public static class OnsBenchmarks
{
    public const string Edition = "April 2026, provisional";
    public const string Source = "ONS Annual Survey of Hours and Earnings, Table 14.7a: annual gross pay, full-time employee jobs, UK";
    public const string SourceUrl = "https://www.ons.gov.uk/employmentandlabourmarket/peopleinwork/earningsandworkinghours/datasets/occupation4digitsoc2010ashetable14";

    // Copied from ASHE 2026 provisional, Table 14.7a, "Full-Time" sheet (SOC 2020 codes). Pounds, rounded to the pound.
    public static readonly IReadOnlyList<OnsOccupation> Occupations =
    [
        new("2131", "IT project managers", 31, 64564m, [(10, 37039m), (20, 43219m), (25, 46166m), (30, 48461m), (40, 53580m), (50, 59647m), (60, 62938m), (70, 71114m), (75, 73690m)]),
        new("2132", "IT managers", 205, 68367m, [(10, 35014m), (20, 41927m), (25, 44526m), (30, 47371m), (40, 52133m), (50, 58086m), (60, 64373m), (70, 75005m), (75, 79585m), (80, 84775m), (90, 103474m)]),
        new("2133", "IT business analysts, architects and systems designers", 184, 73232m, [(10, 36577m), (20, 44179m), (25, 47285m), (30, 50269m), (40, 57206m), (50, 64326m), (60, 71562m), (70, 80788m), (75, 86010m), (80, 91628m)]),
        new("2134", "Programmers and software development professionals", 362, 69121m, [(10, 33352m), (20, 40335m), (25, 43509m), (30, 46769m), (40, 53009m), (50, 59863m), (60, 67275m), (70, 75825m), (75, 82149m), (80, 88504m), (90, 114051m)]),
        new("2135", "Cyber security professionals", 42, 65522m, [(10, 35843m), (20, 42726m), (25, 45758m), (30, 47206m), (40, 52018m), (50, 55373m), (60, 63360m), (70, 70549m), (75, 74299m)]),
        new("2136", "IT quality and testing professionals", 20, 47938m, [(30, 38879m), (40, 41953m), (50, 45165m), (60, 49306m)]),
        new("2137", "IT network professionals", 25, 64051m, [(10, 35250m), (20, 42192m), (25, 45628m), (30, 47752m), (40, 53825m), (50, 56591m), (60, 59573m), (70, 66430m), (75, 71354m)]),
        new("2139", "Information technology professionals n.e.c.", 64, 66137m, [(10, 32091m), (20, 41510m), (25, 44569m), (30, 46825m), (40, 52274m), (50, 59048m), (60, 65352m), (70, 72722m), (75, 77228m), (80, 83541m)]),
        new("2141", "Web design professionals", 11, 54533m, [(20, 34005m), (25, 38634m), (30, 39834m), (40, 45119m), (50, 50963m), (60, 55775m), (70, 62933m)]),
        new("3133", "Database administrators and web content technicians", 32, 48652m, [(10, 26744m), (20, 31480m), (25, 33641m), (30, 35567m), (40, 38098m), (50, 40998m), (60, 45283m), (70, 50978m), (75, 53601m)]),
        new("3544", "Data analysts", 69, 48475m, [(10, 28498m), (20, 31644m), (25, 34079m), (30, 35473m), (40, 38266m), (50, 41247m), (60, 44311m), (70, 48378m), (75, 50448m), (80, 53946m)]),
    ];

    private static readonly Dictionary<string, OnsOccupation> ByCode = Occupations.ToDictionary(o => o.Code);

    public static OnsOccupation Get(string code) => ByCode[code];

    /// <summary>
    /// The ONS occupation a role most likely falls under, from its job title first and its category second.
    /// Only an approximation: ONS codes people by what they do, and an advert's title is all there is to go on.
    /// </summary>
    public static OnsOccupation For(RoleCluster role)
    {
        var t = " " + role.Title.ToLowerInvariant() + " ";
        bool Has(params string[] words) => words.Any(w => t.Contains(w, StringComparison.Ordinal));

        if (Has("project manager", "programme manager", "delivery manager", "scrum master")) return Get("2131");
        if (Has("head of", "it manager", "engineering manager", "development manager", "director")) return Get("2132");
        if (Has("architect", "business analyst", "systems analyst", "solution designer")) return Get("2133");
        if (Has("data analyst", "bi analyst", "insight analyst", "reporting analyst", "mi analyst")) return Get("3544");
        if (Has("database administrator", " dba ")) return Get("3133");
        if (Has("network engineer", "network architect")) return Get("2137");
        if (Has("web designer", "ux designer", "ui designer")) return Get("2141");

        return role.Category switch
        {
            "security" => Get("2135"),
            "qa" => Get("2136"),
            "cloud" => Get("2139"),
            _ => Get("2134"),
        };
    }

    /// <summary>
    /// Where <paramref name="pay"/> falls in the occupation's spread, interpolating between the published percentiles.
    /// Past the lowest or highest published percentile it reports that percentile and flags the salary as outside it.
    /// </summary>
    public static PayPosition Position(OnsOccupation o, decimal pay)
    {
        var p = o.Percentiles;
        if (pay < p[0].Pay) return new(p[0].Percentile, BelowRange: true, AboveRange: false);
        if (pay > p[^1].Pay) return new(p[^1].Percentile, BelowRange: false, AboveRange: true);
        for (var i = 1; i < p.Count; i++)
        {
            if (pay > p[i].Pay) continue;
            var (lo, hi) = (p[i - 1], p[i]);
            var share = hi.Pay == lo.Pay ? 0m : (pay - lo.Pay) / (hi.Pay - lo.Pay);
            return new((int)Math.Round(lo.Percentile + share * (hi.Percentile - lo.Percentile)), false, false);
        }
        return new(p[^1].Percentile, false, false);
    }

    /// <summary>
    /// Live salaried roles grouped by occupation, each group's median advert against the ONS median.
    /// Groups with fewer than <paramref name="minRoles"/> roles are left out; biggest groups first.
    /// </summary>
    public static IReadOnlyList<OnsComparison> Compare(IEnumerable<RoleView> roles, int minRoles = 5) =>
        roles.Select(r => (Role: r, Mid: Insights.RoleMidpoint(r)))
            .Where(x => x.Mid is not null)
            .GroupBy(x => For(x.Role.Cluster))
            .Where(g => g.Count() >= minRoles)
            .Select(g =>
            {
                var sorted = g.Select(x => x.Mid!.Value).Order().ToList();
                var median = Math.Round(SalaryEstimator.Percentile(sorted, 0.5) / 500m) * 500m;
                return new OnsComparison(g.Key, sorted.Count, median, Position(g.Key, median));
            })
            .OrderByDescending(c => c.Roles).ThenBy(c => c.Occupation.Code)
            .ToList();

    /// <summary>"62nd", "below the 10th", "above the 90th": a position put into words.</summary>
    public static string Describe(PayPosition p) =>
        p.BelowRange ? $"below the {Ordinal(p.Percentile)} percentile"
        : p.AboveRange ? $"above the {Ordinal(p.Percentile)} percentile"
        : $"around the {Ordinal(p.Percentile)} percentile";

    public static string Ordinal(int n) =>
        (n % 100) is 11 or 12 or 13 ? $"{n}th" : (n % 10) switch { 1 => $"{n}st", 2 => $"{n}nd", 3 => $"{n}rd", _ => $"{n}th" };
}
