using System.Diagnostics;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;

namespace RoleRadar.Tests;

/// <summary>
/// The real app: Program.cs run in this process exactly as <c>dotnet RoleRadar.Web.dll</c> runs it (every registration,
/// the startup work and the whole middleware pipeline), on a free local port. Settings are passed as command-line
/// arguments, which override appsettings.json as they would in production.
/// <para>
/// Nothing can reach the network: every HttpClient the app makes (job boards, registers, postcodes) fails at once, so
/// the ingestion worker can run without touching a real service. Only a stand-in server a test runs on this machine is
/// reachable. This uses the hook Microsoft's own test host relies on: the "HostBuilding"/"HostBuilt" diagnostic events,
/// raised on the thread that builds the host.
/// </para>
/// </summary>
public sealed class RealApp : IAsyncDisposable
{
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(60);
    /// <summary>Which RealApp the current thread is starting, so hosts built by other tests running in parallel are left alone.</summary>
    private static readonly AsyncLocal<RealApp?> Starting = new();

    private readonly TaskCompletionSource<IHost> _built = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IHost? _host;
    private Action<IServiceCollection>? _services;

    static RealApp() => DiagnosticListener.AllListeners.Subscribe(new HostingObserver());

    private RealApp() { }

    public HttpClient Http { get; private set; } = null!;
    public IServiceProvider Services => _host!.Services;

    /// <param name="services">Optional replacements, registered after the app's own so they win, such as a mailer that only records.</param>
    /// <param name="waitUntilReady">Wait for /health to answer 200, as a deploy does; off only to see the app before it is ready.</param>
    public static async Task<RealApp> StartAsync(IReadOnlyDictionary<string, string> settings, Action<IServiceCollection>? services = null,
        bool waitUntilReady = true)
    {
        var app = new RealApp { _services = services };
        string[] args =
        [
            "--applicationName=RoleRadar.Web",           // finds the static assets manifest, as `dotnet RoleRadar.Web.dll` does
            $"--contentRoot={AppContext.BaseDirectory}",
            "--environment=Production",
            "--urls=http://127.0.0.1:0",
            "--Logging:LogLevel:Default=None",
            "--RoleRadar:ShutdownDrainSeconds=0",        // tests stop hundreds of apps; one that needs the wait sets it
            .. settings.Select(s => $"--{s.Key}={s.Value}"),
        ];
        var thread = new Thread(() =>
        {
            Starting.Value = app;
            try
            {
                var result = typeof(Program).Assembly.EntryPoint!.Invoke(null, [args]);
                if (result is Task task) task.GetAwaiter().GetResult();
                app._exited.TrySetResult();
            }
            catch (Exception ex)
            {
                app._built.TrySetException(ex);
                app._exited.TrySetException(ex);
            }
        }) { IsBackground = true, Name = "RealApp" };
        thread.Start();

        app._host = await app._built.Task.WaitAsync(StartLimit);
        var lifetime = app._host.Services.GetRequiredService<IHostApplicationLifetime>();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (lifetime.ApplicationStarted.Register(() => started.TrySetResult()))
            await Task.WhenAny(started.Task, app._exited.Task).WaitAsync(StartLimit);
        if (app._exited.Task.IsCompleted) await app._exited.Task;   // startup failed: surface why

        var address = app._host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        app.Http = new HttpClient { BaseAddress = new Uri(address) };
        // As a deploy does (round 4, PR 08): the app counts as started once /health says it has warmed up.
        if (waitUntilReady)
        {
            var until = Stopwatch.StartNew();
            while ((await app.Http.GetAsync("/health")).StatusCode != System.Net.HttpStatusCode.OK)
            {
                if (until.Elapsed > StartLimit) throw new TimeoutException("The app never reported ready on /health");
                await Task.Delay(50);
            }
        }
        return app;
    }

    public async ValueTask DisposeAsync()
    {
        Http?.Dispose();
        if (_host is null) return;
        // As Ctrl+C would: Program's app.Run() returns, and it disposes the host itself. A test that already stopped the
        // app (the drain test, #307) may find it gone: then there's nothing to stop, only its exit to wait for.
        if (!_exited.Task.IsCompleted)
            try { _host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication(); }
            catch (ObjectDisposedException) { }
        await _exited.Task.WaitAsync(StartLimit);
    }

    /// <summary>
    /// Fails every request at once, except to this machine: a test can start its own stand-in server there, such as
    /// <see cref="FakePolaris"/> (#152). No real service the app calls lives on a loopback address.
    /// </summary>
    private sealed class NoNetwork() : DelegatingHandler(new SocketsHttpHandler())
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            request.RequestUri is { IsLoopback: true }
                ? base.SendAsync(request, ct)
                : throw new HttpRequestException($"Tests never reach the network ({request.RequestUri?.Host}).");
    }

    private sealed class HostingObserver : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
    {
        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "Microsoft.Extensions.Hosting") listener.Subscribe(this);
        }

        public void OnNext(KeyValuePair<string, object?> e)
        {
            if (Starting.Value is not { } app) return;
            if (e is { Key: "HostBuilding", Value: IHostBuilder builder })
                builder.ConfigureServices(s =>
                {
                    s.ConfigureAll<HttpClientFactoryOptions>(o =>
                        o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = new NoNetwork()));
                    app._services?.Invoke(s);
                });
            else if (e is { Key: "HostBuilt", Value: IHost host })
                app._built.TrySetResult(host);
        }

        public void OnCompleted() { }
        public void OnError(Exception error) { }
    }
}
