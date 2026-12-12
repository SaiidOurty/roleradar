using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using RoleRadar.Infrastructure.Data;

namespace RoleRadar.Tests;

/// <summary>The databases tests run against: SQLite (local runs, the default) and PostgreSQL (production).</summary>
public enum TestDatabase { Sqlite, Postgres }

/// <summary>
/// A fresh database with the schema created, for tests that need storage; dispose it with the test class.
/// <list type="bullet">
/// <item>SQLite by default: in memory on one shared connection, or a temporary file when contexts need their own connections.</item>
/// <item>PostgreSQL when <c>ROLERADAR_TEST_DB=postgres</c> is set (CI runs the whole suite a second time this way), or when a
/// test asks for it: a new database on the server in <see cref="Postgres.Variable"/>, built by the real migrations as
/// production's is, and dropped afterwards. Every context gets its own connection.</item>
/// </list>
/// </summary>
internal sealed class TestDb : IDisposable
{
    /// <summary>The database for tests that don't choose one: PostgreSQL when the suite is run on it, otherwise SQLite.</summary>
    public static TestDatabase Default =>
        string.Equals(Environment.GetEnvironmentVariable("ROLERADAR_TEST_DB"), "postgres", StringComparison.OrdinalIgnoreCase)
            ? TestDatabase.Postgres : TestDatabase.Sqlite;

    private readonly SqliteConnection? _sharedSqlite;
    private readonly string? _sqliteFile;
    private readonly string? _postgres;

    public TestDatabase Kind { get; }

    public RoleRadarDbContext Context { get; }

    public TestDb() : this(Default) { }

    /// <param name="separateConnections">
    /// Give each context its own connection to the same database, as two app instances would have (for SQLite, a file).
    /// PostgreSQL contexts always have their own.
    /// </param>
    public TestDb(TestDatabase kind, bool separateConnections = false)
    {
        Kind = kind;
        if (kind == TestDatabase.Postgres)
        {
            _postgres = Postgres.CreateDatabase();
            Context = NewContext();
            Context.Database.Migrate();
            return;
        }

        if (separateConnections)
            _sqliteFile = Path.Combine(Path.GetTempPath(), $"roleradar-test-{Guid.NewGuid():N}.db");
        else
        {
            _sharedSqlite = new SqliteConnection("Data Source=:memory:");
            _sharedSqlite.Open();
        }
        Context = NewContext();
        Context.Database.EnsureCreated();
    }

    /// <summary>Another context on the same database, e.g. to check what was saved without the first one's tracking.</summary>
    public RoleRadarDbContext NewContext(params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<RoleRadarDbContext>();
        Use(options);
        return new RoleRadarDbContext(options.AddInterceptors(interceptors).Options);
    }

    /// <summary>Points a context's options at this database, e.g. for a service provider in a test.</summary>
    public void Use(DbContextOptionsBuilder options)
    {
        if (_postgres is not null) options.UseNpgsql(_postgres);
        else if (_sharedSqlite is not null) options.UseSqlite(_sharedSqlite);
        else options.UseSqlite($"Data Source={_sqliteFile}");
    }

    public void Dispose()
    {
        Context.Dispose();
        _sharedSqlite?.Dispose();
        if (_sqliteFile is not null)
        {
            SqliteConnection.ClearAllPools();
            File.Delete(_sqliteFile);
        }
        if (_postgres is not null) Postgres.DropDatabase(_postgres);
    }
}

/// <summary>
/// The PostgreSQL server tests may use, from <see cref="Variable"/> (a connection string with rights to create databases).
/// Each test gets a database of its own, so tests never see each other's data and nothing is shared with any real database.
/// </summary>
internal static class Postgres
{
    public const string Variable = "ROLERADAR_TEST_POSTGRES";

    private static string? Server => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } server ? server : null;

    /// <summary>
    /// Whether PostgreSQL tests run here: when a server is configured, and always in CI (where GitHub sets CI=true), so a
    /// missing server fails the build there rather than quietly skipping the tests.
    /// </summary>
    public static bool Available => Server is not null || Environment.GetEnvironmentVariable("CI") is { Length: > 0 };

    public const string SkipReason = $"No PostgreSQL configured: set {Variable} to a server connection string to run this.";

    /// <summary>Creates an empty database and returns its connection string.</summary>
    public static string CreateDatabase()
    {
        var server = Server ?? throw new InvalidOperationException(SkipReason);
        var name = $"roleradar_test_{Guid.NewGuid():N}";
        using (var admin = new NpgsqlConnection(server))
        {
            admin.Open();
            using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin);
            create.ExecuteNonQuery();
        }
        return new NpgsqlConnectionStringBuilder(server) { Database = name }.ConnectionString;
    }

    public static void DropDatabase(string connectionString)
    {
        using (var pooled = new NpgsqlConnection(connectionString)) NpgsqlConnection.ClearPool(pooled);
        var name = new NpgsqlConnectionStringBuilder(connectionString).Database;
        using var admin = new NpgsqlConnection(Server);
        admin.Open();
        using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", admin);
        drop.ExecuteNonQuery();
    }

    /// <summary>The databases a database-dependent theory runs on: SQLite always, PostgreSQL when <see cref="Available"/>.</summary>
    public static TheoryData<TestDatabase> AndSqlite()
    {
        var databases = new TheoryData<TestDatabase> { TestDatabase.Sqlite };
        if (Available) databases.Add(TestDatabase.Postgres);
        return databases;
    }
}

/// <summary>A test that needs PostgreSQL: skipped only where none is configured, and never in CI (see <see cref="Postgres.Available"/>).</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (!Postgres.Available) Skip = Postgres.SkipReason;
    }
}
