using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using RoleRadar.Infrastructure.Sources;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class RetryHandlerTests
{
    private const string Url = "https://board.test/search?keywords=dotnet";
    private static readonly HttpRequestOptionsKey<string> Marker = new("test.marker");

    [Fact]
    public async Task A_temporary_failure_is_retried_until_it_succeeds()
    {
        var board = new Board(Status(HttpStatusCode.ServiceUnavailable), Status(HttpStatusCode.OK));
        var request = Get();

        using var response = await Client(board).SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, board.Calls);
        Assert.Equal(1, RetryHandler.RetriesOf(request));
        Assert.Same(request, response.RequestMessage);
    }

    [Fact]
    public async Task A_dropped_connection_is_retried() =>
        Assert.Equal(HttpStatusCode.OK, (await Client(new Board(Throw(new HttpRequestException("reset")), Status(HttpStatusCode.OK))).SendAsync(Get())).StatusCode);

    [Fact]
    public async Task An_attempt_with_no_answer_is_retried()
    {
        var board = new Board(Hang, Status(HttpStatusCode.OK));

        using var response = await Client(board, attemptTimeout: TimeSpan.FromMilliseconds(100)).SendAsync(Get());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, board.Calls);
    }

    [Fact]
    public async Task When_every_attempt_fails_the_last_answer_is_returned_after_three_tries()
    {
        var board = new Board(Status(HttpStatusCode.BadGateway), Status(HttpStatusCode.ServiceUnavailable), Status(HttpStatusCode.GatewayTimeout), Status(HttpStatusCode.OK));
        var request = Get();

        using var response = await Client(board).SendAsync(request);

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.Equal(3, board.Calls);
        Assert.Equal(2, RetryHandler.RetriesOf(request));
    }

    [Fact]
    public async Task When_no_attempt_answers_it_is_a_timeout_not_a_cancellation()
    {
        var board = new Board(Hang, Hang, Hang);

        await Assert.ThrowsAsync<TimeoutException>(() => Client(board, attemptTimeout: TimeSpan.FromMilliseconds(50)).SendAsync(Get()));
        Assert.Equal(3, board.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.NotImplemented)]
    public async Task A_permanent_error_is_not_retried(HttpStatusCode status)
    {
        var board = new Board(Status(status), Status(HttpStatusCode.OK));
        var request = Get();

        using var response = await Client(board).SendAsync(request);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(1, board.Calls);
        Assert.Equal(0, RetryHandler.RetriesOf(request));
    }

    [Fact]
    public async Task Each_retry_sends_a_fresh_copy_of_the_request_and_disposes_the_failed_answer()
    {
        var failed = new Tracked();
        var board = new Board(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = failed }, Status(HttpStatusCode.OK));
        var request = Get();
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", "a2V5Og==");
        request.Options.Set(Marker, "kept");

        using var response = await Client(board).SendAsync(request);

        Assert.True(failed.Disposed);
        Assert.Equal(2, board.Requests.Count);
        Assert.Same(request, board.Requests[0].Message);
        var retry = board.Requests[1];
        Assert.NotSame(request, retry.Message);
        Assert.Equal((HttpMethod.Get, new Uri(Url), "Basic a2V5Og==", "kept"), (retry.Method, retry.Uri, retry.Authorization, retry.Marker));
    }

    [Fact]
    public async Task A_request_with_a_body_is_sent_once()
    {
        var board = new Board(Status(HttpStatusCode.ServiceUnavailable), Status(HttpStatusCode.OK));

        using var response = await Client(board).SendAsync(new HttpRequestMessage(HttpMethod.Post, Url) { Content = new StringContent("{}") });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(1, board.Calls);
    }

    [Fact]
    public async Task Retry_after_in_seconds_is_waited_for()
    {
        var board = new Board(RetryAfter(new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(400))), Status(HttpStatusCode.OK));
        var clock = Stopwatch.StartNew();

        using var response = await Client(board).SendAsync(Get());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(clock.Elapsed >= TimeSpan.FromMilliseconds(380), $"waited {clock.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task Retry_after_as_a_date_is_waited_for()
    {
        // HTTP dates are whole seconds: one second after the handler's "now".
        var board = new Board(RetryAfter(new RetryConditionHeaderValue(Now.AddSeconds(1))), Status(HttpStatusCode.OK));
        var clock = Stopwatch.StartNew();

        using var response = await Client(board, clock: new FixedClock(Now)).SendAsync(Get());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(clock.Elapsed >= TimeSpan.FromMilliseconds(950), $"waited {clock.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task A_board_asking_for_too_long_a_wait_is_not_waited_for()
    {
        var board = new Board(RetryAfter(new RetryConditionHeaderValue(TimeSpan.FromMinutes(5))), Status(HttpStatusCode.OK));
        var clock = Stopwatch.StartNew();

        using var response = await Client(board).SendAsync(Get());

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(1, board.Calls);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Shutting_down_during_a_wait_stops_at_once()
    {
        // On a clock that never moves, the 20 s wait can only end by cancellation: shutting down is the one way out.
        // (Timed with a stopwatch instead, this was flaky when the machine was busy: the cancel itself ran late.)
        var board = new Board(RetryAfter(new RetryConditionHeaderValue(TimeSpan.FromSeconds(20))), Status(HttpStatusCode.OK));
        var clock = new FrozenClock();
        using var shutdown = new CancellationTokenSource();

        var sending = Client(board, clock: clock).SendAsync(Get(), shutdown.Token);
        await clock.Waiting.WaitAsync(TestLimit);
        await shutdown.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending.WaitAsync(TestLimit));
        Assert.Equal(1, board.Calls);
    }

    [Fact]
    public async Task Shutting_down_during_an_attempt_is_a_cancellation_not_a_timeout()
    {
        var board = new Board(Hang, Status(HttpStatusCode.OK));
        using var shutdown = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        var thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client(board).SendAsync(Get(), shutdown.Token));

        Assert.True(shutdown.IsCancellationRequested);
        Assert.Equal(1, board.Calls);
    }

    [Fact]
    public async Task The_clients_overall_timeout_ends_the_retries()
    {
        // The first attempt fails at once and the second hangs. Each attempt may take 5 s but the whole call only 1 s, so
        // only the client's overall timeout can end the second attempt, and no third starts. (Racing a 150 ms attempt
        // limit against a 250 ms overall one was flaky when the machine was busy.)
        var board = new Board(Status(HttpStatusCode.ServiceUnavailable), Hang, Status(HttpStatusCode.OK));
        var http = Client(board, attemptTimeout: TimeSpan.FromSeconds(5));
        http.Timeout = TimeSpan.FromSeconds(1);

        var thrown = await Assert.ThrowsAsync<TaskCanceledException>(() => http.SendAsync(Get()));

        Assert.IsType<TimeoutException>(thrown.InnerException);
        Assert.Equal(2, board.Calls);
    }

    private static HttpClient Client(Board board, TimeSpan? attemptTimeout = null, TimeProvider? clock = null) =>
        new(new RetryHandler(baseDelay: TimeSpan.FromMilliseconds(1), attemptTimeout: attemptTimeout ?? TimeSpan.FromSeconds(5), clock: clock) { InnerHandler = board });

    private static HttpRequestMessage Get() => new(HttpMethod.Get, Url);

    /// <summary>How long a test waits for something that should happen at once, so a bug fails it rather than hanging it.</summary>
    private static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(15);

    /// <summary>A clock that never moves: a wait on it ends only by cancellation. <see cref="Waiting"/> completes when one starts.</summary>
    private sealed class FrozenClock : TimeProvider
    {
        private readonly TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Waiting => _waiting.Task;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _waiting.TrySetResult();
            return new NeverFires();
        }

        private sealed class NeverFires : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => default;
        }
    }

    private static Func<HttpRequestMessage, HttpResponseMessage> Status(HttpStatusCode status) => _ => new HttpResponseMessage(status);

    private static Func<HttpRequestMessage, HttpResponseMessage> Throw(Exception ex) => _ => throw ex;

    private static Func<HttpRequestMessage, HttpResponseMessage> RetryAfter(RetryConditionHeaderValue after) => _ =>
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = after;
        return response;
    };

    /// <summary>Stands for a board that never answers: the handler sees it waiting until cancelled.</summary>
    private static readonly Func<HttpRequestMessage, HttpResponseMessage> Hang = _ => throw new HangSignal();

    private sealed class HangSignal : Exception;

    private sealed record Sent(HttpRequestMessage Message, HttpMethod Method, Uri? Uri, string? Authorization, string? Marker);

    /// <summary>Answers each call with the next scripted step, and records what was sent.</summary>
    private sealed class Board(params Func<HttpRequestMessage, HttpResponseMessage>[] steps) : HttpMessageHandler
    {
        public List<Sent> Requests { get; } = [];
        public int Calls => Requests.Count;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(new(request, request.Method, request.RequestUri, request.Headers.Authorization?.ToString(),
                request.Options.TryGetValue(Marker, out var marker) ? marker : null));
            try { return steps[Requests.Count - 1](request); }
            catch (HangSignal)
            {
                await Task.Delay(Timeout.Infinite, ct);
                throw new InvalidOperationException("unreachable");
            }
        }
    }

    private sealed class Tracked() : StringContent("")
    {
        public bool Disposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
