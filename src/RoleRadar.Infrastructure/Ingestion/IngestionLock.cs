using Microsoft.EntityFrameworkCore;
using Npgsql;
using RoleRadar.Infrastructure.Data;

namespace RoleRadar.Infrastructure.Ingestion;

/// <summary>
/// One copy of the app polls the job boards at a time (round 4, PR 08). During a rolling deploy the old and new copies
/// run side by side for a minute, and each one's worker would otherwise fetch from Reed and write the same rows at once.
/// On PostgreSQL this is a session advisory lock on its own connection. Disposing the turn unlocks it explicitly: closing
/// a pooled connection only returns it to the pool, and the session (with its lock) would live on. A copy that dies
/// mid-poll frees it too, since its connections drop. SQLite runs as a single local process, so every turn is granted.
/// </summary>
public static class IngestionLock
{
    /// <summary>The advisory lock's key: "RRpoll" in ASCII. Any number works as long as nothing else on the database uses it.</summary>
    public const long Key = 0x5252_706F_6C6C;

    /// <summary>The lock, held until disposed; null when another copy holds it.</summary>
    public static async Task<IAsyncDisposable?> TryTakeAsync(RoleRadarDbContext db, CancellationToken ct = default)
    {
        if (!db.Database.IsNpgsql()) return new Turn(null);
        var connection = new NpgsqlConnection(db.Database.GetConnectionString());
        try
        {
            await connection.OpenAsync(ct);
            await using var take = new NpgsqlCommand("SELECT pg_try_advisory_lock(@key)", connection);
            take.Parameters.AddWithValue("key", Key);
            if (await take.ExecuteScalarAsync(ct) is true) return new Turn(connection);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
        await connection.DisposeAsync();
        return null;
    }

    private sealed class Turn(NpgsqlConnection? connection) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            if (connection is null) return;
            try
            {
                await using var release = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", connection);
                release.Parameters.AddWithValue("key", Key);
                await release.ExecuteScalarAsync();
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
