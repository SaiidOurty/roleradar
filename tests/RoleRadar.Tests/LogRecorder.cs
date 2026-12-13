using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace RoleRadar.Tests;

/// <summary>Records log entries with their fields ({ElapsedMs}, {Adverts}…), so tests can check what a log says.</summary>
public sealed class LogRecorder : ILoggerProvider
{
    private readonly ConcurrentQueue<Entry> _entries = new();

    public sealed record Entry(string Category, LogLevel Level, string Message, IReadOnlyDictionary<string, object?> Fields)
    {
        public object? this[string field] => Fields[field];
    }

    /// <summary>Everything logged so far, oldest first.</summary>
    public IReadOnlyList<Entry> Entries => [.. _entries];

    public IReadOnlyList<Entry> Starting(string text) => [.. _entries.Where(e => e.Message.StartsWith(text, StringComparison.Ordinal))];

    public ILogger<T> For<T>() => new Logger<T>(new LoggerFactory([this]));

    public ILogger CreateLogger(string category) => new Recorder(category, _entries);

    public void Dispose() { }

    private sealed class Recorder(string category, ConcurrentQueue<Entry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel level) => true;

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> format)
        {
            var fields = state as IEnumerable<KeyValuePair<string, object?>> ?? [];
            entries.Enqueue(new Entry(category, level, format(state, exception), fields.ToDictionary(f => f.Key, f => f.Value)));
        }
    }
}
