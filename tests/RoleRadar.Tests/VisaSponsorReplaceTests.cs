using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Companies;
using RoleRadar.Infrastructure.Data;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Replacing the stored sponsors is all or nothing: a failure leaves the previous edition in place.</summary>
public sealed class VisaSponsorReplaceTests
{
    private const string Header = "Organisation Name,Town/City,County,Type & Rating,Route";
    private static readonly string[] WithFSecure = [Header, "F-Secure Ltd,Gerrards Cross,,Worker (A rating),Skilled Worker"];
    private static readonly string[] WithOther = [Header, "Other Ltd,York,,Worker (A rating),Skilled Worker"];
    private static readonly DateOnly Monday = new(2026, 12, 7), Tuesday = new(2026, 12, 8), Wednesday = new(2026, 12, 9);

    /// <summary>Each test runs on SQLite and, where one is available (always in CI), on PostgreSQL as production is.</summary>
    public static TheoryData<TestDatabase> Databases => Postgres.AndSqlite();

    [Theory, MemberData(nameof(Databases))]
    public async Task A_new_edition_replaces_the_previous_one(TestDatabase database)
    {
        using var db = new TestDb(database, separateConnections: true);
        var service = await ServiceWithMondaysEditionAsync(db);

        Assert.Equal(1, await service.StoreAsync(WithOther, Tuesday));

        await using var check = db.NewContext();
        Assert.Equal("other", Assert.Single(await check.VisaSponsors.ToListAsync()).Key);
        Assert.Equal([Monday, Tuesday], (await check.VisaSponsorReads.Select(r => r.ListedOn).ToListAsync()).Order());
    }

    [Theory, MemberData(nameof(Databases))]
    public async Task A_replacement_that_fails_part_way_keeps_the_previous_edition(TestDatabase database)
    {
        using var db = new TestDb(database, separateConnections: true);
        var log = new CapturedLog();
        var service = await ServiceWithMondaysEditionAsync(db, log);
        await RecordReadAsync(db, Tuesday);   // makes Tuesday's save fail after the old sponsors have been deleted

        await Assert.ThrowsAsync<DbUpdateException>(() => service.StoreAsync(WithOther, Tuesday));

        await using var check = db.NewContext();
        Assert.Equal("f secure", Assert.Single(await check.VisaSponsors.ToListAsync()).Key);
        Assert.Equal([Monday, Tuesday], (await check.VisaSponsorReads.Select(r => r.ListedOn).ToListAsync()).Order());
        var error = Assert.Single(log.Entries, e => e.Level == LogLevel.Error);
        Assert.Contains("2026-12-08", error.Message);
        Assert.IsType<DbUpdateException>(error.Exception);
    }

    [Theory, MemberData(nameof(Databases))]
    public async Task After_a_failed_replacement_the_next_edition_is_stored_normally(TestDatabase database)
    {
        using var db = new TestDb(database, separateConnections: true);
        var service = await ServiceWithMondaysEditionAsync(db);
        await RecordReadAsync(db, Tuesday);
        await Assert.ThrowsAsync<DbUpdateException>(() => service.StoreAsync(WithOther, Tuesday));

        Assert.Equal(1, await service.StoreAsync(WithOther, Wednesday));

        await using var check = db.NewContext();
        Assert.Equal("other", Assert.Single(await check.VisaSponsors.ToListAsync()).Key);
        Assert.Equal(Wednesday, (await service.LastReadAsync())!.ListedOn);
    }

    [Theory, MemberData(nameof(Databases))]
    public async Task A_register_download_that_fails_changes_nothing(TestDatabase database)
    {
        using var db = new TestDb(database, separateConnections: true);
        var service = await ServiceWithMondaysEditionAsync(db, client: new VisaSponsorClient(new HttpClient(new BrokenDownload()), new FixedClock(Now),
            NullLogger<VisaSponsorClient>.Instance));

        await Assert.ThrowsAsync<IOException>(() => service.RefreshAsync());

        await using var check = db.NewContext();
        Assert.Equal("f secure", Assert.Single(await check.VisaSponsors.ToListAsync()).Key);
        Assert.Equal(Monday, Assert.Single(await check.VisaSponsorReads.ToListAsync()).ListedOn);
    }

    [Theory, MemberData(nameof(Databases))]
    public async Task Two_replacements_of_the_same_edition_at_once_leave_one_whole_edition(TestDatabase database)
    {
        // Two contexts on their own connections to one database, as two app instances would be.
        using var db = new TestDb(database, separateConnections: true);
        db.Context.Listings.AddRange(Listing(company: "F-Secure"), Listing(company: "Other Ltd"));
        await db.Context.SaveChangesAsync();
        await using var first = db.NewContext();
        await using var second = db.NewContext();

        var attempts = await Task.WhenAll(
            Attempt(Service(first).StoreAsync(WithFSecure, Tuesday)),
            Attempt(Service(second).StoreAsync(WithOther, Tuesday)));

        Assert.Single(attempts, failure => failure is null);
        Assert.IsType<DbUpdateException>(Assert.Single(attempts, failure => failure is not null));
        await using var check = db.NewContext();
        var keys = await check.VisaSponsors.Select(s => s.Key).ToListAsync();
        Assert.True(keys is ["f secure"] or ["other"], $"stored: {string.Join(", ", keys)}");
        Assert.Equal(Tuesday, Assert.Single(await check.VisaSponsorReads.ToListAsync()).ListedOn);
    }

    // The race forced, not left to timing, on PostgreSQL as production runs it. (SQLite can't interleave two swaps at all:
    // a write transaction there takes the whole database from its start, so the second waits until the first is done.)

    [PostgresFact]
    public Task The_same_edition_stored_twice_at_once_leaves_one_whole_edition() =>
        RaceAsync(oldEditionStored: true, first: (WithOther, Tuesday), second: (WithFSecure, Tuesday));

    [PostgresFact]
    public Task Two_editions_stored_at_once_leave_one_whole_edition() =>
        RaceAsync(oldEditionStored: true, first: (WithOther, Tuesday), second: (WithFSecure, Wednesday));

    [PostgresFact]
    public Task Two_first_ever_editions_stored_at_once_leave_one_whole_edition() =>
        RaceAsync(oldEditionStored: false, first: (WithOther, Tuesday), second: (WithFSecure, Wednesday));

    /// <summary>
    /// Runs two replacements so that they genuinely overlap: both are inside their transactions before either deletes,
    /// the first deletes, the second's delete then runs while the first still holds the old rows (PostgreSQL is checked
    /// to be making it wait when there are rows to wait on), and only then does the first save and commit. Whatever
    /// happens to the second, the table must hold exactly one edition, whole, and the reads only the editions stored.
    /// </summary>
    private static async Task RaceAsync(bool oldEditionStored, (string[] Lines, DateOnly Date) first, (string[] Lines, DateOnly Date) second)
    {
        using var db = new TestDb(TestDatabase.Postgres);
        if (oldEditionStored) await ServiceWithMondaysEditionAsync(db);
        else
        {
            db.Context.Listings.AddRange(Listing(company: "F-Secure"), Listing(company: "Other Ltd"));
            await db.Context.SaveChangesAsync();
        }
        Pause firstDelete = new(), firstSave = new(), secondDelete = new(), secondSave = new();
        await using var a = db.NewContext(new PauseBefore(firstDelete, firstSave));
        await using var b = db.NewContext(new PauseBefore(secondDelete, secondSave));

        var firstAttempt = Attempt(Service(a).StoreAsync(first.Lines, first.Date));
        var secondAttempt = Attempt(Service(b).StoreAsync(second.Lines, second.Date));
        await Task.WhenAll(firstDelete.Reached, secondDelete.Reached).WaitAsync(Pause.Limit);   // both transactions are open
        await firstDelete.ContinueTo(firstSave);                                                 // the first has deleted the old rows
        secondDelete.Continue();                                                                 // the second deletes while it holds them
        if (oldEditionStored) await WaitUntilWaitingOnALockAsync(db);
        else await secondSave.Reached.WaitAsync(Pause.Limit);
        firstSave.Continue();
        secondSave.Continue();
        Exception?[] attempts = [await firstAttempt, await secondAttempt];

        var stored = new[] { first, second }.Where((_, i) => attempts[i] is null).ToList();
        Assert.NotEmpty(stored);
        // Overlapping as forced, they can't both stand: the database refuses one, as a serialization failure (40001) or a
        // duplicate edition (23505).
        var refused = Assert.IsType<PostgresException>(Assert.Single(attempts, failure => failure is not null)!.GetBaseException());
        Assert.Contains(refused.SqlState, new[] { PostgresErrorCodes.SerializationFailure, PostgresErrorCodes.UniqueViolation });
        await using var check = db.NewContext();
        var keys = (await check.VisaSponsors.Select(s => s.Key).ToListAsync()).Order().ToList();
        Assert.True(stored.Any(e => keys.SequenceEqual(Keys(e.Lines))),
            $"stored: [{string.Join(", ", keys)}]; first failed: {attempts[0]?.GetBaseException().Message ?? "no"}; second failed: {attempts[1]?.GetBaseException().Message ?? "no"}");
        var expectedReads = stored.Select(e => e.Date).Concat(oldEditionStored ? [Monday] : []).Distinct().Order();
        Assert.Equal(expectedReads, (await check.VisaSponsorReads.Select(r => r.ListedOn).ToListAsync()).Order());
    }

    private static IEnumerable<string> Keys(string[] lines) => lines.Skip(1).Select(l => VisaSponsors.Key(l.Split(',')[0])).Order();

    /// <summary>Until PostgreSQL reports a query in this database blocked on a lock another transaction holds.</summary>
    private static async Task WaitUntilWaitingOnALockAsync(TestDb db)
    {
        await using var watcher = db.NewContext();
        var deadline = DateTime.UtcNow + Pause.Limit;
        while (await watcher.Database.SqlQueryRaw<int>(
                   "SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'").SingleAsync() == 0)
        {
            Assert.True(DateTime.UtcNow < deadline, "the second replacement never waited on the first one's rows");
            await Task.Delay(20);
        }
    }

    /// <summary>A point a replacement stops at until the test lets it go on.</summary>
    private sealed class Pause
    {
        public static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _go = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Reached => _reached.Task;
        public void Continue() => _go.TrySetResult();

        /// <summary>Lets the replacement go on and waits for it to reach <paramref name="next"/>.</summary>
        public Task ContinueTo(Pause next)
        {
            Continue();
            return next.Reached.WaitAsync(Limit);
        }

        public Task StopAsync()
        {
            _reached.TrySetResult();
            return _go.Task.WaitAsync(Limit);
        }
    }

    /// <summary>Test-only: stops a context's replacement before its delete and before its save's inserts.</summary>
    private sealed class PauseBefore(Pause delete, Pause save) : DbCommandInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken ct = default)
        {
            await StopAsync(command);
            return result;
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken ct = default)
        {
            await StopAsync(command);
            return result;
        }

        private Task StopAsync(DbCommand command) => command.CommandText switch
        {
            var sql when sql.Contains("DELETE FROM visa_sponsors") => delete.StopAsync(),
            var sql when sql.Contains("INSERT INTO visa_sponsor") => save.StopAsync(),   // the save's batch, either table first
            _ => Task.CompletedTask,
        };
    }

    private static async Task<VisaSponsorService> ServiceWithMondaysEditionAsync(TestDb db, CapturedLog? log = null, VisaSponsorClient? client = null)
    {
        db.Context.Listings.AddRange(Listing(company: "F-Secure"), Listing(company: "Other Ltd"));
        await db.Context.SaveChangesAsync();
        var service = Service(db.Context, log, client);
        Assert.Equal(1, await service.StoreAsync(WithFSecure, Monday));
        return service;
    }

    private static async Task RecordReadAsync(TestDb db, DateOnly listedOn)
    {
        await using var other = db.NewContext();
        other.VisaSponsorReads.Add(new VisaSponsorRead { ListedOn = listedOn });
        await other.SaveChangesAsync();
    }

    private static VisaSponsorService Service(RoleRadarDbContext db, CapturedLog? log = null, VisaSponsorClient? client = null) =>
        new(db, client ?? new VisaSponsorClient(new HttpClient(), new FixedClock(Now), NullLogger<VisaSponsorClient>.Instance),
            (ILogger<VisaSponsorService>?)log ?? NullLogger<VisaSponsorService>.Instance);

    private static async Task<Exception?> Attempt(Task work)
    {
        try { await work; return null; }
        catch (Exception ex) { return ex; }
    }

    /// <summary>GOV.UK's page names a new edition, then the CSV download breaks part way.</summary>
    private sealed class BrokenDownload : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(
            request.RequestUri!.ToString() == VisaSponsorClient.PublicationUrl
                ? new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                        {"public_updated_at":"2026-12-09T10:00:00+00:00","details":{"attachments":[
                          {"content_type":"text/csv","url":"https://assets.publishing.service.gov.uk/media/y/Register.csv"}]}}
                        """),
                }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BreaksAfterHeader()) });
    }

    private sealed class BreaksAfterHeader : Stream
    {
        private bool _sentHeader;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_sentHeader) throw new IOException("connection reset");
            _sentHeader = true;
            var bytes = System.Text.Encoding.UTF8.GetBytes(Header + "\nF-Secure Ltd,Gerrards");
            bytes.CopyTo(buffer, offset);
            return bytes.Length;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed record Entry(LogLevel Level, string Message, Exception? Exception);

    private sealed class CapturedLog : ILogger<VisaSponsorService>
    {
        public ConcurrentQueue<Entry> Entries { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format) =>
            Entries.Enqueue(new(level, format(state, ex), ex));
    }
}
