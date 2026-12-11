namespace RoleRadar.Core;

public enum TimelineEventKind { FirstAdvert, NewAdvertiser, Repost, LastSeen }

public sealed record TimelineEvent(DateTimeOffset At, TimelineEventKind Kind, string Advertiser, string Detail);

/// <summary>The history of one role, as shown on its page.</summary>
public static partial class Insights
{
    /// <summary>
    /// The role's history, oldest first: its first advert, each further advertiser, each repost and when it was last seen.
    /// Reposts follow the rule of <see cref="RoleCluster.RepostCount"/>: the same advertiser on the same job board again
    /// after <see cref="RoleCluster.RepostGap"/>. Its copy picked up by another board later is not a repost.
    /// </summary>
    public static IReadOnlyList<TimelineEvent> Timeline(RoleCluster cluster)
    {
        var events = new List<TimelineEvent>();
        var advertisers = new HashSet<string>();
        var lastPost = new Dictionary<(string Poster, JobSource Board), DateTimeOffset>();
        foreach (var l in cluster.Listings.DistinctBy(l => l.SourceKey).OrderBy(l => l.AdvertisedFrom).ThenBy(l => l.SourceKey, StringComparer.Ordinal))
        {
            var at = l.AdvertisedFrom;
            var key = Text.PosterKey(l.Company);
            var who = l.Company.Length > 0 ? l.Company : "Unnamed advertiser";
            if (events.Count == 0)
                events.Add(new(at, TimelineEventKind.FirstAdvert, who, $"First advert, on {l.Source}"));
            else if (!advertisers.Contains(key))
                events.Add(new(at, TimelineEventKind.NewAdvertiser, who, $"Also advertised by {who}"));
            else if (lastPost.TryGetValue((key, l.Source), out var previous) && at - previous >= RoleCluster.RepostGap)
                events.Add(new(at, TimelineEventKind.Repost, who, $"Re-posted as new after {(int)(at - previous).TotalDays} days"));
            advertisers.Add(key);
            lastPost[(key, l.Source)] = at;
        }
        if (events.Count > 0)
            events.Add(new(cluster.LastSeenAt, TimelineEventKind.LastSeen, "", "Last seen on a job board"));
        return events;
    }
}
