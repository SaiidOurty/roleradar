using System.Threading.RateLimiting;

namespace RoleRadar.Web;

/// <summary>
/// At most 5 contact messages an hour per IP address (#188). The count lives only in this in-memory limiter: the address
/// is never logged, stored or put in the mail, and the framework drops a visitor's entry once its window has passed, so
/// nothing about them is kept after the hour (the privacy page says so). A restart forgets everything.
/// </summary>
public sealed class ContactRateLimit(int perWindow = ContactRateLimit.PerHour, TimeSpan? window = null) : IDisposable
{
    public const int PerHour = 5;

    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(ip =>
        RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = perWindow,
            Window = window ?? TimeSpan.FromHours(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        }));

    /// <summary>True, and one message counted, if this address may send now.</summary>
    public bool TryTake(string ip)
    {
        using var lease = _limiter.AttemptAcquire(ip);
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
