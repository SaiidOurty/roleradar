using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RoleRadar.Core;
using RoleRadar.Infrastructure;
using RoleRadar.Infrastructure.Companies;
using RoleRadar.Infrastructure.Data;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// The schema as production's database runs it: built by the migrations on PostgreSQL, with its constraints enforced
/// (SQLite ignores column lengths). Each test has a database of its own on the test server, never a real one.
/// </summary>
[Trait("Database", "PostgreSQL")]
public sealed class PostgresIntegrationTests : IDisposable
{
    private const string BeforeOutcome = "20261212000000_ClearZeroApplicationCounts";
    private const string Outcome = "20261212120000_AddIngestionRunOutcome";
    private const string PlaceLocations = "20261213120000_AddPlaceLocations";
    private const string SharedNameCount = "20261214120000_AddPlaceSharedNameCount";
    private const string PayHistory = "20261217120000_AddPayHistory";
    private const string SkillNeedsMigration = "20261224120000_AddSkillNeeds";
    private const string LatestMigration = "20261226130000_AddPageCheckedAt";

    private readonly string? _database = Postgres.Available ? Postgres.CreateDatabase() : null;

    [PostgresFact]
    public async Task Every_migration_applies_to_a_fresh_database_and_matches_the_model()
    {
        await using var db = Context();

        await db.Database.MigrateAsync();

        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
        Assert.Equal(LatestMigration, (await db.Database.GetAppliedMigrationsAsync()).Last());
        Assert.False(db.Database.HasPendingModelChanges());
        await db.Database.MigrateAsync();   // a second start finds nothing to do
    }

    [PostgresFact]
    public async Task Pay_history_columns_store_figures_and_rows_from_before_read_as_not_measured()
    {
        await using var db = Context();
        await db.Database.MigrateAsync(SharedNameCount);
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO market_days (\"Day\", \"Category\", \"RecordedAt\", \"Backfilled\", \"LiveAdverts\", \"LiveRoles\", \"NewRoles\", " +
            "\"RepostedRoles\", \"MultiAgencyRoles\", \"DuplicateShare\", \"AgencyShare\", \"HiddenSalaryShare\", \"Skills\") " +
            "VALUES ('2026-12-16', 'all', now(), false, 1, 1, 0, 0, 0, 0, 0, 0, '{{}}')");

        await db.Database.MigrateAsync();
        db.MarketDays.Add(new MarketDay
        {
            Day = new DateOnly(2026, 12, 17), Category = "all", RecordedAt = DateTimeOffset.UtcNow,
            SalaryRoles = 12, SalaryP25 = 52_500, MedianSalary = 55_000, SalaryP75 = 60_000,
            DayRateRoles = 11, DayRateP25 = 450, DayRateMedian = 502.5m, DayRateP75 = 575,
        });
        await db.SaveChangesAsync();
        var rows = await db.MarketDays.AsNoTracking().OrderBy(d => d.Day).ToListAsync();

        Assert.Equal(((int?)null, (int?)null), (rows[0].SalaryRoles, rows[0].DayRateRoles));
        Assert.Equal((12, 52_500m, 60_000m), (rows[1].SalaryRoles, rows[1].SalaryP25, rows[1].SalaryP75));
        Assert.Equal((11, 450m, 502.5m, 575m), (rows[1].DayRateRoles, rows[1].DayRateP25, rows[1].DayRateMedian, rows[1].DayRateP75));
    }

    [PostgresFact]
    public async Task The_closed_at_column_comes_and_goes_without_touching_the_adverts()
    {
        // #165, both ways: Down drops only the column and keeps the adverts; Up again gives them back open (null).
        await using var db = Context();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync();
        var listing = Listing(".NET Developer");
        listing.ClosedAt = Now;
        db.Listings.Add(listing);
        await db.SaveChangesAsync();
        Assert.Equal(["ClosedAt timestamp with time zone YES"], await Rows(db, """
            SELECT column_name || ' ' || data_type || ' ' || is_nullable
            FROM information_schema.columns WHERE table_name = 'listings' AND column_name = 'ClosedAt'
            """));

        await migrator.MigrateAsync(PayHistory);
        Assert.Empty(await Rows(db, "SELECT column_name FROM information_schema.columns WHERE table_name = 'listings' AND column_name = 'ClosedAt'"));
        Assert.Equal([".NET Developer"], await Rows(db, """SELECT "Title" FROM listings"""));

        await migrator.MigrateAsync();
        Assert.Equal(["open"], await Rows(db, """SELECT coalesce("ClosedAt"::text, 'open') FROM listings"""));
    }

    [PostgresFact]
    public async Task The_skill_needs_column_comes_and_goes_without_touching_the_adverts()
    {
        // #162, both ways: Down drops only the column and keeps the adverts; Up again gives them back as "not read for
        // skills yet" (null), which the details service re-reads.
        await using var db = Context();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync();
        var listing = Listing("Data Analyst");
        listing.SkillNeeds = "+SQL;~Python";
        db.Listings.Add(listing);
        await db.SaveChangesAsync();
        Assert.Equal(["SkillNeeds character varying(1000) YES"], await Rows(db, """
            SELECT column_name || ' ' || data_type || '(' || character_maximum_length || ') ' || is_nullable
            FROM information_schema.columns WHERE table_name = 'listings' AND column_name = 'SkillNeeds'
            """));

        await migrator.MigrateAsync(PayHistory);
        Assert.Empty(await Rows(db, "SELECT column_name FROM information_schema.columns WHERE table_name = 'listings' AND column_name = 'SkillNeeds'"));
        Assert.Equal(["Data Analyst"], await Rows(db, """SELECT "Title" FROM listings"""));

        await migrator.MigrateAsync();
        Assert.Equal(["not read"], await Rows(db, """SELECT coalesce("SkillNeeds", 'not read') FROM listings"""));
    }

    [PostgresFact]
    public async Task The_run_outcome_columns_exist_as_the_model_describes()
    {
        await using var db = Context();
        await db.Database.MigrateAsync();

        var columns = await Rows(db, """
            SELECT column_name || ' ' || data_type || coalesce('(' || character_maximum_length || ')', '') || ' ' || is_nullable
            FROM information_schema.columns
            WHERE table_name = 'ingestion_runs' AND column_name IN ('Outcome', 'Retries', 'SearchesFailed', 'SearchesSucceeded')
            ORDER BY column_name
            """);

        Assert.Equal(["Outcome character varying(16) NO", "Retries integer NO", "SearchesFailed integer NO", "SearchesSucceeded integer NO"], columns);
    }

    [PostgresFact]
    public async Task The_outcome_migration_marks_earlier_runs_by_whether_they_failed_and_can_be_undone()
    {
        await using var db = Context();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeOutcome);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO ingestion_runs ("StartedAt", "FinishedAt", "Fetched", "Added", "Updated", "Sources", "Error") VALUES
              ('2026-12-01T09:00:00Z', '2026-12-01T09:05:00Z', 4000, 10, 3990, 'Reed', NULL),
              ('2026-12-01T15:00:00Z', '2026-12-01T15:01:00Z', 0, 0, 0, 'Reed', 'Reed returned 503')
            """);

        await migrator.MigrateAsync();

        Assert.Equal(["Complete 0 0 0", "Failed 0 0 0"], await Rows(db,
            """SELECT "Outcome" || ' ' || "SearchesSucceeded" || ' ' || "SearchesFailed" || ' ' || "Retries" FROM ingestion_runs ORDER BY "Id" """));

        await migrator.MigrateAsync(BeforeOutcome);
        Assert.Empty(await Rows(db, "SELECT column_name FROM information_schema.columns WHERE table_name = 'ingestion_runs' AND column_name = 'Outcome'"));
        Assert.Equal(2, (await Rows(db, "SELECT \"Id\"::text FROM ingestion_runs")).Count);
        await migrator.MigrateAsync();
    }

    [PostgresFact]
    public async Task The_place_locations_table_is_added_alongside_existing_data_and_removed_again_without_touching_it()
    {
        await using var db = Context();
        var migrator = db.GetService<IMigrator>();
        // An advert stored first: saved with today's model, then the schema is taken back to before this migration.
        await migrator.MigrateAsync();
        db.Listings.Add(Listing(location: "Cambridge"));
        await db.SaveChangesAsync();
        await migrator.MigrateAsync(Outcome);

        await migrator.MigrateAsync();
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO place_locations ("Key", "Name", "Latitude", "Longitude", "Outcome", "Version", "CheckedAt")
            VALUES ('cambridge', 'Cambridge', 52.2, 0.12, 'Town', '1.abc', now()), ('switzerland', 'Switzerland', NULL, NULL, 'NotFound', '1.abc', now())
            """);
        Assert.Equal(["Key character varying(200) NO", "Latitude double precision YES", "Outcome character varying(24) NO"], await Rows(db, """
            SELECT column_name || ' ' || data_type || coalesce('(' || character_maximum_length || ')', '') || ' ' || is_nullable
            FROM information_schema.columns
            WHERE table_name = 'place_locations' AND column_name IN ('Key', 'Latitude', 'Outcome')
            ORDER BY column_name
            """));

        // Rolling back drops only the new table: the adverts are untouched, and migrating forward again works.
        await migrator.MigrateAsync(Outcome);
        Assert.Empty(await Rows(db, "SELECT table_name::text FROM information_schema.tables WHERE table_name = 'place_locations'"));
        Assert.Equal(["Cambridge"], await Rows(db, "SELECT \"Location\" FROM listings"));
        await migrator.MigrateAsync();
        Assert.Empty(await Rows(db, "SELECT \"Key\" FROM place_locations"));
    }

    [PostgresFact]
    public async Task The_shared_name_count_is_added_as_0_to_stored_places_and_removed_again_without_touching_them()
    {
        await using var db = Context();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(PlaceLocations);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO place_locations ("Key", "Name", "Latitude", "Longitude", "Outcome", "Version", "CheckedAt")
            VALUES ('farnham', 'Farnham', 51.21, -0.8, 'Town', '1.abc', now())
            """);

        await migrator.MigrateAsync();
        Assert.Equal(["farnham 0 Town"], await Rows(db, "SELECT \"Key\" || ' ' || \"SharesNameWith\" || ' ' || \"Outcome\" FROM place_locations"));

        // Rolling back drops only the column: the stored place stays, and migrating forward again works.
        await migrator.MigrateAsync(PlaceLocations);
        Assert.Empty(await Rows(db, "SELECT column_name::text FROM information_schema.columns WHERE table_name = 'place_locations' AND column_name = 'SharesNameWith'"));
        Assert.Equal(["farnham 51.21"], await Rows(db, "SELECT \"Key\" || ' ' || \"Latitude\" FROM place_locations"));
        await migrator.MigrateAsync();
    }

    [PostgresFact]
    public async Task The_schema_has_no_foreign_keys_and_every_table_has_a_primary_key()
    {
        await using var db = Context();
        await db.Database.MigrateAsync();

        Assert.Empty(await Rows(db, "SELECT constraint_name FROM information_schema.table_constraints WHERE constraint_type = 'FOREIGN KEY'"));
        Assert.Empty(await Rows(db, """
            SELECT t.table_name FROM information_schema.tables t
            WHERE t.table_schema = current_schema() AND t.table_type = 'BASE TABLE' AND NOT EXISTS (
              SELECT 1 FROM information_schema.table_constraints c
              WHERE c.table_name = t.table_name AND c.table_schema = t.table_schema AND c.constraint_type = 'PRIMARY KEY')
            """));
    }

    [PostgresFact]
    public async Task The_same_advert_from_one_board_cannot_be_stored_twice()
    {
        await using var db = await MigratedAsync();
        db.Listings.Add(Listing(externalId: "42"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        db.Listings.Add(Listing(externalId: "42"));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, await SqlStateOfAsync(db.SaveChangesAsync()));
    }

    [PostgresFact]
    public async Task One_register_edition_cannot_be_recorded_twice()
    {
        await using var db = await MigratedAsync();
        db.VisaSponsorReads.Add(new VisaSponsorRead { ListedOn = new DateOnly(2026, 12, 8) });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        db.VisaSponsorReads.Add(new VisaSponsorRead { ListedOn = new DateOnly(2026, 12, 8) });

        Assert.Equal(PostgresErrorCodes.UniqueViolation, await SqlStateOfAsync(db.SaveChangesAsync()));
    }

    [PostgresFact]
    public async Task A_run_must_have_an_outcome()
    {
        await using var db = await MigratedAsync();

        Assert.Equal(PostgresErrorCodes.NotNullViolation, await SqlStateOfAsync(db.Database.ExecuteSqlRawAsync(
            """INSERT INTO ingestion_runs ("StartedAt", "Fetched", "Added", "Updated", "Sources", "Outcome", "SearchesSucceeded", "SearchesFailed", "Retries") VALUES (now(), 0, 0, 0, '', NULL, 0, 0, 0)""")));
    }

    [PostgresFact]
    public async Task Column_lengths_are_enforced_unlike_on_sqlite()
    {
        await using var db = await MigratedAsync();

        db.Listings.Add(Listing(title: new string('x', 301)));

        Assert.Equal(PostgresErrorCodes.StringDataRightTruncation, await SqlStateOfAsync(db.SaveChangesAsync()));
    }

    [PostgresFact]
    public async Task The_app_starts_on_postgresql_with_production_shaped_settings()
    {
        // As Coolify configures it, with made-up keys; the worker is off, so nothing calls a job board.
        var services = new ServiceCollection().AddLogging();
        services.AddRoleRadar(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:RoleRadar"] = _database,
            ["Reed:ApiKey"] = "not-a-real-key", ["CompaniesHouse:ApiKey"] = "not-a-real-key", ["Claude:ApiKey"] = "not-a-real-key",
            ["Adzuna:AppId"] = "", ["Adzuna:AppKey"] = "",
            ["RoleRadar:IngestEveryHours"] = "6", ["RoleRadar:PublicUrl"] = "https://roleradar.example",
        }).Build(), runIngestionWorker: false);
        await using var app = services.BuildServiceProvider();

        await app.InitialiseRoleRadarAsync();

        using var scope = app.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
        Assert.True(db.Database.IsNpgsql());
        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
        Assert.False(await db.Listings.AnyAsync(l => l.Source == JobSource.Demo));   // a job board is configured: no demo data
    }

    private RoleRadarDbContext Context() => new(new DbContextOptionsBuilder<RoleRadarDbContext>().UseNpgsql(_database).Options);

    private async Task<RoleRadarDbContext> MigratedAsync()
    {
        var db = Context();
        await db.Database.MigrateAsync();
        return db;
    }

    private static async Task<List<string>> Rows(RoleRadarDbContext db, string sql)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync()) rows.Add(reader.GetString(0));
        return rows;
    }

    /// <summary>The PostgreSQL error code the work failed with (e.g. 23505, a unique key broken).</summary>
    private static async Task<string> SqlStateOfAsync(Task work)
    {
        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => work);
        return Assert.IsType<PostgresException>(thrown as PostgresException ?? thrown.InnerException).SqlState;
    }

    public void Dispose()
    {
        if (_database is not null) Postgres.DropDatabase(_database);
    }
}
