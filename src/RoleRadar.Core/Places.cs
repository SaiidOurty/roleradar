namespace RoleRadar.Core;

/// <summary>
/// Turns the many ways job boards write a place into one name per town or city:
/// "London, UK", "City of London", "Farringdon, Central London" and "South West London" are all London;
/// "Leeds, West Yorkshire" is Leeds; "Glasgow City" is Glasgow; "Ocean Village, Southampton" is Southampton.
/// </summary>
public static class UkPlace
{
    // Whole-country or nation parts carry no place information.
    private static readonly HashSet<string> Countries = new(StringComparer.OrdinalIgnoreCase)
        { "uk", "u.k.", "united kingdom", "gb", "great britain", "england", "scotland", "wales", "northern ireland", "remote", "hybrid" };

    // Counties and regions written after a town ("Woking, Surrey"). Most end in "shire", "England" or "(Region)"; these don't.
    private static readonly HashSet<string> Counties = new(StringComparer.OrdinalIgnoreCase)
    {
        "surrey", "kent", "essex", "sussex", "east sussex", "west sussex", "middlesex", "norfolk", "suffolk", "devon", "cornwall",
        "dorset", "somerset", "rutland", "cumbria", "northumberland", "county durham", "merseyside", "tyne & wear", "tyne and wear",
        "west midlands", "east midlands", "west yorkshire", "south yorkshire", "north yorkshire", "east yorkshire", "yorkshire",
        "east riding of yorkshire", "isle of wight", "east of england", "fife", "lothian", "midlothian", "west lothian", "east lothian",
        "highland", "highlands", "gwynedd", "powys", "gwent", "glamorgan", "south glamorgan", "county antrim", "antrim", "county down",
        "county armagh", "county tyrone", "county londonderry", "county fermanagh", "borders", "scottish borders",
    };

    // London's boroughs and its best-known business districts, written alone by some advertisers ("Islington").
    // Names shared with towns elsewhere are left out or given in full ("Richmond upon Thames", not "Richmond").
    private static readonly HashSet<string> LondonAreas = new(StringComparer.OrdinalIgnoreCase)
    {
        "westminster", "islington", "camden", "hackney", "tower hamlets", "southwark", "lambeth", "kensington", "chelsea",
        "kensington and chelsea", "hammersmith", "fulham", "hammersmith and fulham", "wandsworth", "greenwich", "lewisham",
        "newham", "haringey", "ealing", "brent", "barnet", "croydon", "bromley", "hounslow", "hillingdon", "harrow", "enfield",
        "waltham forest", "redbridge", "barking", "barking and dagenham", "havering", "bexley", "merton",
        "kingston upon thames", "richmond upon thames", "canary wharf", "shoreditch", "farringdon", "holborn", "clerkenwell",
        "soho", "mayfair", "paddington", "kings cross", "king's cross", "aldgate", "moorgate", "liverpool street", "marylebone",
        "covent garden", "old street", "battersea", "vauxhall", "whitechapel", "st pauls", "st paul's", "london bridge",
        "bloomsbury", "fitzrovia", "euston", "wapping", "docklands", "white city", "chiswick", "wimbledon", "the city",
    };

    /// <summary>The town or city a location names, or null when it names none ("UK", "Remote").</summary>
    public static string? Name(string? location)
    {
        if (string.IsNullOrWhiteSpace(location)) return null;
        var parts = location.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(Tidy)
            .Where(p => p.Length > 0 && !Countries.Contains(p))
            .ToList();
        if (parts.Count == 0) return null;
        if (parts.Count == 1) return parts[0];

        // "Town, County" keeps the town; "District, Town" keeps the town.
        var towns = parts.Where(p => !IsCounty(p)).ToList();
        if (towns.Count == 0) return parts[0];
        return towns.Count == 1 || parts.Count(IsCounty) > 0 ? towns[0] : towns[^1];
    }

    /// <summary>
    /// A name too broad to stand for one place: a country, nation, county or region ("Essex", "South West England",
    /// "Tyne and Wear"). Some council districts share these patterns ("Bath and North East Somerset"), so check for a
    /// district first.
    /// </summary>
    public static bool IsBroadArea(string? name) =>
        !string.IsNullOrWhiteSpace(name) && (Countries.Contains(name.Trim()) || IsCounty(name.Trim()));

    private static string Tidy(string part)
    {
        var p = part.Trim().TrimEnd('.');
        if (p.EndsWith("(Region)", StringComparison.OrdinalIgnoreCase)) p = p[..^"(Region)".Length].Trim();
        if (p.StartsWith("City of ", StringComparison.OrdinalIgnoreCase)) p = p["City of ".Length..];
        if (p.StartsWith("Greater ", StringComparison.OrdinalIgnoreCase)) p = p["Greater ".Length..];
        if (p.EndsWith(" City", StringComparison.OrdinalIgnoreCase) && !p.Contains(" and ", StringComparison.OrdinalIgnoreCase)) p = p[..^" City".Length];
        // Every part of London ("Central London", "South West London", "The City") is London.
        if (p.Equals("London", StringComparison.OrdinalIgnoreCase) || p.EndsWith(" London", StringComparison.OrdinalIgnoreCase)
            || LondonAreas.Contains(p)) return "London";
        return p.Length == 0 ? "" : char.ToUpperInvariant(p[0]) + p[1..];
    }

    private static bool IsCounty(string part) =>
        Counties.Contains(part) || part.EndsWith("shire", StringComparison.OrdinalIgnoreCase)
        || part.EndsWith(" England", StringComparison.OrdinalIgnoreCase)
        // Council areas named after several towns ("Bournemouth, Christchurch and Poole").
        || part.Contains(" and ", StringComparison.OrdinalIgnoreCase);
}
