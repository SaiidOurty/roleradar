using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>#188: five messages per address per window, each address counted on its own, and a fresh start after the window.</summary>
public class ContactRateLimitTests
{
    [Fact]
    public void Five_messages_are_allowed_and_the_sixth_is_refused()
    {
        using var limit = new ContactRateLimit();

        Assert.All(Enumerable.Range(0, 5), _ => Assert.True(limit.TryTake("203.0.113.5")));
        Assert.False(limit.TryTake("203.0.113.5"));
        Assert.True(limit.TryTake("203.0.113.6"));   // another visitor isn't affected
    }

    [Fact]
    public async Task After_the_window_the_address_may_send_again()
    {
        using var limit = new ContactRateLimit(perWindow: 2, window: TimeSpan.FromMilliseconds(300));
        Assert.True(limit.TryTake("203.0.113.5"));
        Assert.True(limit.TryTake("203.0.113.5"));
        Assert.False(limit.TryTake("203.0.113.5"));

        await Task.Delay(TimeSpan.FromSeconds(1.5));

        Assert.True(limit.TryTake("203.0.113.5"));
    }
}
