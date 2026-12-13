using System.Data.Common;
using Microsoft.Extensions.Logging;

namespace RoleRadar.Infrastructure.Data;

/// <summary>
/// A database read for an optional part of a page: what it found, or that the database couldn't be read. The rest of the
/// page comes from the analysed snapshot in memory, so it can still be shown while the database is down.
/// </summary>
public sealed record OptionalRead<T>(T Value, bool Available)
{
    /// <summary>
    /// Runs the read. Only a database failure counts as unavailable; any other exception is a bug and still escapes, as
    /// does cancellation.
    /// </summary>
    public static async Task<OptionalRead<T>> FromAsync(Func<Task<T>> read, T fallback, ILogger log, string what)
    {
        try
        {
            return new(await read(), true);
        }
        catch (DbException ex)
        {
            // EF Core has already logged the failure with its details; this says what visitors are missing.
            log.LogWarning("{What} unavailable: the database could not be read ({Error})", what, ex.GetType().Name);
            return new(fallback, false);
        }
    }
}
