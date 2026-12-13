using System.Data.Common;
using Microsoft.Extensions.Logging.Abstractions;
using RoleRadar.Infrastructure.Data;

namespace RoleRadar.Tests;

/// <summary>Only a database failure makes an optional page part unavailable; anything else still surfaces (issue #29).</summary>
public sealed class OptionalReadTests
{
    [Fact]
    public async Task A_database_failure_makes_the_part_unavailable()
    {
        var read = await OptionalRead<string>.FromAsync(() => throw new FakeDatabaseError(), "fallback", NullLogger.Instance, "Test");

        Assert.Equal(("fallback", false), (read.Value, read.Available));
    }

    [Fact]
    public async Task Any_other_failure_is_a_bug_and_still_escapes()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            OptionalRead<string>.FromAsync(() => throw new InvalidOperationException("a bug"), "fallback", NullLogger.Instance, "Test"));
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            OptionalRead<string>.FromAsync(() => throw new OperationCanceledException(), "fallback", NullLogger.Instance, "Test"));
    }

    private sealed class FakeDatabaseError() : DbException("The database is down");
}
