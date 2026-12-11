using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoleRadar.Infrastructure.Data;

namespace RoleRadar.Tests;

/// <summary>
/// A fresh in-memory SQLite database with the schema created, for tests that need storage.
/// It lives as long as its connection, so dispose it with the test class.
/// </summary>
internal sealed class TestDb : IDisposable
{
    public SqliteConnection Connection { get; } = new("Data Source=:memory:");

    public RoleRadarDbContext Context { get; }

    public TestDb()
    {
        Connection.Open();
        Context = NewContext();
        Context.Database.EnsureCreated();
    }

    /// <summary>Another context on the same database, e.g. to check what was saved without the first one's tracking.</summary>
    public RoleRadarDbContext NewContext() =>
        new(new DbContextOptionsBuilder<RoleRadarDbContext>().UseSqlite(Connection).Options);

    public void Dispose()
    {
        Context.Dispose();
        Connection.Dispose();
    }
}
