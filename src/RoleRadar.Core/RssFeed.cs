using System.Globalization;
using System.Xml.Linq;

namespace RoleRadar.Core;

/// <summary>RSS 2.0 feed of roles, newest first, so a saved search works as an alert in any feed reader.</summary>
public static class RssFeed
{
    public const int MaxItems = 50;

    /// <param name="pointOf">Where the roles' places are (<see cref="MarketSnapshot.PointOf"/>); needed only with a <c>near</c> place.</param>
    public static XDocument Build(IEnumerable<RoleView> roles, Uri siteRoot, RoleQuery query, DateTimeOffset now, Func<string, GeoPoint?>? pointOf = null)
    {
        var self = new UriBuilder(new Uri(siteRoot, "feed.xml")) { Query = query.ToQueryString() }.Uri;
        var area = Categories.Find(query.Category)?.Name ?? "UK tech";
        var title = string.IsNullOrWhiteSpace(query.Q) ? $"Role Radar: new {area} roles" : $"Role Radar: new {area} roles matching “{query.Q.Trim()}”";
        if (query.MinScore is > 0) title += $", score {query.MinScore}+";
        if (query.VisaSponsor) title += ", from visa sponsors";
        if (query.Mode is { } mode && mode != WorkMode.Unknown) title += mode == WorkMode.Office ? ", office-based" : $", {mode.ToString().ToLowerInvariant()}";
        if (query.Contract is { } contract) title += contract ? ", contract" : ", permanent";
        if (query.Ir35 is { } status) title += status == Ir35.Outside ? " outside IR35" : " inside IR35";
        if (query.Verdict is { } verdict) title += ", " + verdict.Label().ToLowerInvariant();
        if (query.Near is { } near) title += $", within {query.RadiusMiles} miles of {(near.IsPostcodeDistrict ? $"the {near.Label} area" : near.Label)}";

        var items = query.Apply(roles, pointOf)
            .OrderByDescending(r => r.Cluster.FirstAdvertisedAt)
            .Take(MaxItems)
            .Select(r =>
            {
                var link = new Uri(siteRoot, $"roles/{Uri.EscapeDataString(r.Cluster.Key)}").AbsoluteUri;
                var c = r.Cluster;
                var salary = SalaryFigure.Of(r) switch
                {
                    null => "salary not stated",
                    { Basis: PayBasis.Estimated } e => $"around £{e.Min:N0}–£{e.Max:N0}{e.Label}",
                    var p => $"£{p.Min:N0}–£{p.Max:N0}{SalaryFigure.Per(p.Period)}{p.Label}",
                };
                var where = query.Near is null ? c.Location
                    : RoleQuery.IsRemote(r) ? $"{c.Location} · Remote"
                    : query.DistanceTo(r, pointOf!) is { } d2 ? $"{d2.Place} · {d2.Text} away in a straight line" : $"{c.Location} · location not precise";
                var summary = $"{where} · {salary} · {c.Listings.Count} advert(s) from {c.Posters.Count} advertiser(s) · " +
                              $"signal score {r.Signal.Score}/100";
                return new XElement("item",
                    new XElement("title", $"{c.Title} ({r.Signal.Score})"),
                    new XElement("link", link),
                    new XElement("guid", new XAttribute("isPermaLink", "true"), link),
                    new XElement("pubDate", c.FirstAdvertisedAt.ToString("r", CultureInfo.InvariantCulture)),
                    new XElement("description", summary));
            });

        return new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XElement("rss", new XAttribute("version", "2.0"),
                new XElement("channel",
                    new XElement("title", title),
                    new XElement("link", siteRoot.AbsoluteUri),
                    new XElement("description", $"De-duplicated UK {Categories.Find(query.Category)?.Name ?? "tech"} roles with a signal score for how likely each is to be real and open."),
                    new XElement("language", "en-gb"),
                    new XElement("lastBuildDate", now.ToString("r", CultureInfo.InvariantCulture)),
                    new XElement("ttl", 360),
                    new XElement("generator", self.AbsoluteUri),
                    items)));
    }
}
